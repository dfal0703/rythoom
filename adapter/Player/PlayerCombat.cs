using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Core.Combat;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Player;

/// <summary>
/// InputBuffer(Autoload)가 감지한 클릭 시그널을 받아 눈금(정박/엇박)에서 벗어난
/// 정도로 등급(Perfect/Great/Good/Miss)을 매기고, 그 등급에 따라 두 갈래로 처리한다.
///
/// 판정창은 고정 ms가 아니라 BPM 비례(SlotTimingWindow.FromBeatRatios, 눈금 간
/// 최대 도달 가능 오차에 대한 비율)로 정한다 — 원소 BPM이 올라갈수록(예: wind
/// 50bpm) 눈금 간격이 좁아지는데 고정 ms를 쓰면 그 간격보다 판정창이 넓어져
/// Miss가 원천적으로 안 나오는 로드아웃이 생길 수 있어서다.
///
/// 1) 평타: "정박"(0/1/2/3)에서 Perfect나 Great면 그 자리에서 즉시 원소 구체를
///    발사한다. Good은 "맞긴 맞았지만 평타로는 실패한 판정"이라 발사 안 함. 엇박
///    (.5)은 등급과 무관하게 평타 견제 대상이 아니다 — 콤보 전용 눈금.
/// 2) 콤보: Good 이상이면(Miss만 아니면) 정박이든 엇박이든 마디 안 어느 눈금(0,
///    0.5, 1, ... 3.5)에 쳤는지 기록해두고, 마디가 끝나기 직전(Conductor.MeasureTail,
///    라벨 3.7)에 그 마디의 입력 전체를 현재 로드아웃의 악보 프리셋
///    (SheetMusicLibrary)과 대조해서 — 일치하는 악보가 있을 때만 발동시킨다.
///
/// 눈금 하나당 판정은 딱 한 번뿐 — 마구 클릭해서 같은 눈금을 여러 번 노려보는 건
/// 막혀 있다(_slotClaimed). 그래서 콤보는 정확히 필요한 눈금들에 한 번씩만, 나머지
/// 눈금엔 아무것도 안 찍었을 때만 발동한다.
///
/// 데미지 계산(DamageCalculator)은 발사 시점에 미리 해서 투사체엔 값만 실어 보낸다
/// — 투사체 자체는 "얼마나 세게 맞았는지" 모르는 단순 운반체.
/// </summary>
public partial class PlayerCombat : Node
{
    [Export] public PackedScene? ProjectileScene;
    [Export] public PackedScene? FireTornadoScene;
    [Export] public PackedScene? FireAuraScene;
    [Export] public float MuzzleOffset = 0.8f;
    [Export] public float FireTornadoMaxRange = 50f;
    /// <summary>눈금 간 최대 도달 가능 오차(secondsPerBeat / 16) 대비 비율(0~1).
    /// 1을 넘으면 그 등급이 사실상 항상 나와버리니 넘기지 말 것 — SlotTimingWindow.FromBeatRatios 참고.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public double PerfectToleranceRatio = 0.35;
    [Export(PropertyHint.Range, "0,1,0.01")] public double GreatToleranceRatio = 0.60;
    [Export(PropertyHint.Range, "0,1,0.01")] public double GoodToleranceRatio = 0.90;

    /// <summary>클릭 판정이 나올 때마다 발신 — Reticle/RhythmRing이 구독.</summary>
    [Signal]
    public delegate void JudgmentMadeEventHandler(string elementId, string grade);

    /// <summary>마디 판정에서 악보가 매치되어 스킬이 발동할 때마다 발신 —
    /// SheetMusicPanel이 구독해서 초록색으로 잠깐 번쩍인다.</summary>
    [Signal]
    public delegate void ComboMatchedEventHandler(string skillId);

    /// <summary>마디가 끝났는데(라벨 3.7) 뭔가 입력은 있었지만 어떤 악보와도 안
    /// 맞았을 때 발신 — RhythmRing이 구독해서 빨간색으로 잠깐 번쩍인다.</summary>
    [Signal]
    public delegate void ComboFailedEventHandler();

    private Conductor _conductor = null!;
    private InputBuffer _inputBuffer = null!;
    private GameManager _gameManager = null!;
    private FpsController _controller = null!;
    private PackedScene _projectileScene = null!;
    private PackedScene _fireTornadoScene = null!;
    private PackedScene _fireAuraScene = null!;

    /// <summary>이번 마디의 8개 눈금(0, 0.5, 1, ... 3.5)에 입력된 원소. 마디가 끝날
    /// 때마다(MeasureTail) 전부 비운다.</summary>
    private readonly string?[] _measureInputs = new string?[SheetMusic.TickCount];

    /// <summary>같은 인덱스의 _measureInputs가 기록될 때, 그 입력이 이상적인 눈금
    /// 위치에서 몇 초 벗어나 있었는지(부호 있음). 판정 정확도 디버그 로그용.</summary>
    private readonly double?[] _measureOffsets = new double?[SheetMusic.TickCount];

    /// <summary>이번 마디에 각 눈금이 이미 한 번 판정을 받았는지. 마구 클릭해서 같은
    /// 눈금을 여러 번 노려보는 걸 막기 위해 — 한 눈금당 딱 한 번(Miss든 아니든)만
    /// 채점하고, 그 뒤 같은 눈금을 향한 클릭은 전부 무시한다.</summary>
    private readonly bool[] _slotClaimed = new bool[SheetMusic.TickCount];

    public override void _Ready()
    {
        _conductor = GetNode<Conductor>("/root/Conductor");
        _inputBuffer = GetNode<InputBuffer>("/root/InputBuffer");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _controller = GetParent<FpsController>();
        _projectileScene = ProjectileScene ?? GD.Load<PackedScene>("res://scenes/projectile.tscn");
        _fireTornadoScene = FireTornadoScene ?? GD.Load<PackedScene>("res://scenes/fire_tornado.tscn");
        _fireAuraScene = FireAuraScene ?? GD.Load<PackedScene>("res://scenes/fire_aura.tscn");

        _inputBuffer.ElementInput += OnElementInput;
        _conductor.MeasureTail += OnMeasureTail;
    }

    public override void _ExitTree()
    {
        // InputBuffer/Conductor는 Autoload라 씬이 바뀌어도 안 죽는다 — 여기서 구독
        // 해제 안 하면 죽은 씬의 PlayerCombat이 계속 시그널에 매달려 있다가, 다음
        // 클릭 때 죽은 카메라를 참조하려고 해서 예외를 던지고, 그 뒤에 등록된(현재
        // 씬의) 핸들러까지 통째로 실행이 끊긴다.
        _inputBuffer.ElementInput -= OnElementInput;
        _conductor.MeasureTail -= OnMeasureTail;
    }

    private void OnElementInput(string elementId)
    {
        double measureLabel = _conductor.GetMeasureLabel();
        int slot = Mathf.RoundToInt((float)measureLabel * SheetMusic.TicksPerBeat) % _measureInputs.Length;

        if (_slotClaimed[slot])
            return; // 이 눈금은 이번 마디에 이미 판정 끝 — 마구 클릭으로 다시 노려도 소용없음
        _slotClaimed[slot] = true;

        double offsetSeconds = LabelOffsetSeconds(measureLabel, slot);
        var timingWindow = SlotTimingWindow.FromBeatRatios(
            _conductor.SecondsPerBeat, SheetMusic.TickCount,
            PerfectToleranceRatio, GreatToleranceRatio, GoodToleranceRatio);
        var grade = timingWindow.Grade(offsetSeconds);
        EmitSignal(SignalName.JudgmentMade, elementId, grade.ToString());

        if (grade == InputGrade.Miss)
            return;

        _measureInputs[slot] = elementId;
        _measureOffsets[slot] = offsetSeconds;

        bool isOnBeat = slot % SheetMusic.TicksPerBeat == 0; // 정박(0/1/2/3)만. 나머지는 엇박(.5), 콤보 전용.
        if (isOnBeat && grade is InputGrade.Perfect or InputGrade.Great)
            FireProjectile(elementId);
    }

    /// <summary>실제 입력 라벨이 slot의 이상적 라벨(slot/2)에서 몇 초 벗어났는지.
    /// 마디 경계(라벨 0/4)를 넘나드는 근접 입력도 올바르게 보정해서 계산한다.</summary>
    private double LabelOffsetSeconds(double measureLabel, int slot)
    {
        double idealLabel = slot / (double)SheetMusic.TicksPerBeat;
        double deltaLabel = measureLabel - idealLabel;
        if (deltaLabel > 2.0) deltaLabel -= 4.0;
        else if (deltaLabel < -2.0) deltaLabel += 4.0;
        return deltaLabel / 4.0 * _conductor.SecondsPerBeat;
    }

    private void OnMeasureTail()
    {
        var preset = SheetMusicLibrary.Find(_gameManager.LeftElementId, _gameManager.RightElementId);
        var matched = SheetMusicMatcher.Match(preset, _measureInputs);
        if (matched is not null)
        {
            LogAccuracy(matched);
            EmitSignal(SignalName.ComboMatched, matched.SkillId);
            TriggerSkill(matched.SkillId);
        }
        else if (System.Array.Exists(_measureInputs, i => i is not null))
        {
            EmitSignal(SignalName.ComboFailed);
        }

        System.Array.Clear(_measureInputs, 0, _measureInputs.Length);
        System.Array.Clear(_measureOffsets, 0, _measureOffsets.Length);
        System.Array.Clear(_slotClaimed, 0, _slotClaimed.Length);
    }

    /// <summary>매치된 악보의 각 눈금에서 실제 입력이 몇 ms 벗어나 있었는지 디버그 로그.</summary>
    private void LogAccuracy(SheetMusic sheet)
    {
        string details = "";
        for (int i = 0; i < SheetMusic.TickCount; i++)
        {
            if (sheet.Beats[i] is null)
                continue;
            double label = i / (double)SheetMusic.TicksPerBeat;
            double ms = (_measureOffsets[i] ?? 0.0) * 1000.0;
            details += $" | 박자{label}({sheet.Beats[i]}): {ms:+0.0;-0.0;0.0}ms";
        }
        GD.Print($"[PlayerCombat] '{sheet.SkillId}' 판정 정확도{details}");
    }

    private void TriggerSkill(string skillId)
    {
        switch (skillId)
        {
            case "fire_tornado":
                SpawnFireTornado();
                break;
            case "fire_aura":
                SpawnFireAura();
                break;
        }
    }

    /// <summary>조준선이 바닥과 맞닿는 지점을 레이캐스트로 찾아 그 자리에
    /// FireTornado를 스폰한다. 바닥을 못 찾으면(허공을 조준 중) 정면 5m 지점에
    /// 대신 스폰 — 스킬 자체가 취소되지 않도록 하는 폴백.</summary>
    private void SpawnFireTornado()
    {
        if (!_gameManager.TryGetElement("fire", out var fire) || !_gameManager.TryGetElement("wind", out var wind))
            return;

        var camera = _controller.Camera;
        Vector3 origin = camera.GlobalPosition;
        Vector3 direction = -camera.GlobalTransform.Basis.Z;

        var spaceState = _controller.GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(origin, origin + direction * FireTornadoMaxRange);
        query.Exclude = new Godot.Collections.Array<Rid> { _controller.GetRid() };
        var hit = spaceState.IntersectRay(query);

        Vector3 spawnPosition = hit.Count > 0
            ? hit["position"].AsVector3()
            : origin + direction * 5f;

        double tickDamage = DamageCalculator.DualElementDamage(fire, wind);

        var tornado = _fireTornadoScene.Instantiate<FireTornado>();
        tornado.Configure(tickDamage, "fire");
        GetTree().CurrentScene.AddChild(tornado);
        tornado.GlobalPosition = spawnPosition;

        GD.Print("[PlayerCombat] 화염 토네이도 발동!");
    }

    /// <summary>플레이어 몸에 직접 자식으로 붙여서 스폰 — 씬 트리를 통해 이동을
    /// 그대로 따라가므로 매 프레임 위치를 갱신해줄 필요가 없다.</summary>
    private void SpawnFireAura()
    {
        if (!_gameManager.TryGetElement("fire", out var fire) || !_gameManager.TryGetElement("wind", out var wind))
            return;

        double tickDamage = DamageCalculator.DualElementDamage(fire, wind);

        var aura = _fireAuraScene.Instantiate<FireAura>();
        aura.Configure(tickDamage, "fire");
        _controller.AddChild(aura);
        aura.Position = Vector3.Zero;

        GD.Print("[PlayerCombat] 불꽃 오라 발동!");
    }

    private void FireProjectile(string elementId)
    {
        if (!_gameManager.TryGetElement(elementId, out ElementDefinition element))
            return;

        var camera = _controller.Camera;
        Vector3 direction = -camera.GlobalTransform.Basis.Z;
        Vector3 spawnPosition = camera.GlobalPosition + direction * MuzzleOffset;
        double damage = DamageCalculator.SingleElementDamage(element);

        var projectile = _projectileScene.Instantiate<Projectile>();
        projectile.Configure(direction, damage, elementId);
        // GlobalPosition은 트리에 들어간 뒤에 설정해야 함 — Godot 4에서 트리 밖 노드에
        // GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨.
        GetTree().CurrentScene.AddChild(projectile);
        projectile.GlobalPosition = spawnPosition;
    }
}
