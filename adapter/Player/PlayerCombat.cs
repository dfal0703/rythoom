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
    [Export] public PackedScene? FireLaserScene;
    [Export] public float MuzzleOffset = 0.8f;
    [Export] public float FireTornadoMaxRange = 50f;
    /// <summary>눈금 간 최대 도달 가능 오차(secondsPerBeat / 16) 대비 비율(0~1).
    /// 1을 넘으면 그 등급이 사실상 항상 나와버리니 넘기지 말 것 — SlotTimingWindow.FromBeatRatios 참고.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public double PerfectToleranceRatio = 0.35;
    [Export(PropertyHint.Range, "0,1,0.01")] public double GreatToleranceRatio = 0.60;
    [Export(PropertyHint.Range, "0,1,0.01")] public double GoodToleranceRatio = 0.90;

    /// <summary>눈금 하나 간격(secondsPerBeat / TickCount) 대비 비율(0~1) —
    /// 이보다 짧게 눌렀다 떼면 다음 눈금에 계산상 걸쳐 있어도 롱노트 시도로 안 치고
    /// 그냥 단일 노트로 남긴다. 기본값 0.7은 "0.7칸 이상 꾹 눌러야 롱노트" 기획 —
    /// 그 전까지는 전부 단일 노트 취급이고, 잔상(RhythmRing의 HeldElementId 폴링)도
    /// 같은 기준을 써서 이 문턱을 넘기 전엔 홀드 꼬리를 그리지 않는다(HeldElementId
    /// 참고). 문턱 판정은 프레임 수가 아니라 _conductor.SongPositionSeconds(실제
    /// 경과 시간)로 매 프레임 다시 계산하므로 프레임레이트가 달라져도 판정 범위가
    /// 그대로 유지된다.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public double MinHoldRatio = 0.7;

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

    /// <summary>롱노트가 끝날 때마다(뗐거나, 마디/충돌로 강제 종료됐거나) 발신 —
    /// RhythmRing이 구독해서 방금 그 홀드의 잔상(시작~끝 구간)을 마디가 끝날 때까지
    /// 화면에 남겨둔다. 단일 노트(다음 눈금을 못 넘긴 짧은 탭)는 대상이 아님 —
    /// 그건 JudgmentMade의 점 잔상으로 이미 표시됨.</summary>
    [Signal]
    public delegate void HoldNoteEndedEventHandler(string elementId, double startLabel, double endLabel, string grade);

    private Conductor _conductor = null!;
    private InputBuffer _inputBuffer = null!;
    private GameManager _gameManager = null!;
    private FpsController _controller = null!;
    private PackedScene _projectileScene = null!;
    private PackedScene _fireTornadoScene = null!;
    private PackedScene _fireAuraScene = null!;
    private PackedScene _fireLaserScene = null!;

    /// <summary>이번 마디의 8개 눈금(0, 0.5, 1, ... 3.5)에 입력된 원소/노트 종류.
    /// 마디가 끝날 때마다(MeasureTail) 전부 비운다.</summary>
    private readonly BeatNote?[] _measureInputs = new BeatNote?[SheetMusic.TickCount];

    /// <summary>같은 인덱스의 _measureInputs가 기록될 때, 그 입력이 이상적인 눈금
    /// 위치에서 몇 초 벗어나 있었는지(부호 있음). 판정 정확도 디버그 로그용. 롱노트
    /// 중간에 자동으로 채워지는 Hold 눈금은 실제 클릭이 아니라서 오프셋이 없다
    /// (null로 남음).</summary>
    private readonly double?[] _measureOffsets = new double?[SheetMusic.TickCount];

    /// <summary>이번 마디에 각 눈금이 이미 한 번 판정을 받았는지. 마구 클릭해서 같은
    /// 눈금을 여러 번 노려보는 걸 막기 위해 — 한 눈금당 딱 한 번(Miss든 아니든)만
    /// 채점하고, 그 뒤 같은 눈금을 향한 클릭은 전부 무시한다. 롱노트가 자동으로
    /// 채우는 눈금도 마찬가지로 한 번 채워지면 다시 안 건드림.</summary>
    private readonly bool[] _slotClaimed = new bool[SheetMusic.TickCount];

    /// <summary>지금 누르고 있는(아직 안 뗀) 노트의 원소 ID — 없으면 null. 롱노트인지
    /// 아닌지는 여기서 미리 정하지 않는다 — 놓는 순간(EndHoldIfInProgress)에 실제로
    /// 얼마나 오래 눌렀는지(_heldPressSeconds)를 보고서야 판가름한다. RhythmRing이
    /// 폴링해서 누르는 동안의 잔상(꼬리)을 그리는 데도 쓴다
    /// (HeldElementId/HeldStartLabel) — 결과적으로 단일 노트였더라도 누르는 그 짧은
    /// 순간엔 잔상이 살짝 따라다니는데, 실제로는 한두 프레임뿐이라 눈에 띄지 않는다.</summary>
    private string? _heldElementId;

    /// <summary>_heldElementId가 눌린 눈금 인덱스 — 롱노트로 확정되면 여기서부터
    /// 눈금을 채워나간다(판정용, 이산적인 슬롯 인덱스).</summary>
    private int _heldStartSlot;

    /// <summary>_heldElementId가 눌린 순간의 실제(반올림 안 된) 라벨 — 판정에 쓰는
    /// _heldStartSlot(이상적 눈금 위치로 반올림된 값)과는 다르다. RhythmRing이
    /// JudgmentMade로 찍는 단일 노트 점도 정확히 이 값(그 순간의 라벨)을 쓰므로,
    /// 롱노트 잔상의 시작점을 이 값으로 맞춰야 그 점과 잔상이 끊김 없이 이어져
    /// 보인다 — _heldStartSlot을 썼으면 실제 클릭이 정박에서 살짝 벗어난 만큼
    /// 점과 잔상 시작이 어긋나 보였을 것.</summary>
    private double _heldPressLabel;

    /// <summary>_heldElementId가 눌린 시점의 Conductor 곡 재생 위치(초) — 놓는
    /// 시점에서 이 값과의 차이로 "실제로 얼마나 오래 눌렀는지"(MinHoldRatio 비교
    /// 기준)를 잰다. 눈금 인덱스가 아니라 실제 시간을 쓰는 이유: 눈금 경계를
    /// 기준으로 하면(이전 구현) 경계 바로 앞뒤의 아주 짧은 탭도 계산상 다음 눈금에
    /// "닿아서" 롱노트로 오판되기 쉬웠다.</summary>
    private double _heldPressSeconds;

    /// <summary>눈금 하나의 실제 시간 간격(초) — 8개 눈금(TickCount)이 정확히
    /// SecondsPerBeat 하나를 나눠 쓰므로 SecondsPerBeat / TickCount.</summary>
    private double TickIntervalSeconds => _conductor.SecondsPerBeat / SheetMusic.TickCount;

    /// <summary>지금 누르고 있는 노트가 MinHoldRatio 문턱을 이미 넘겨서 "롱노트로
    /// 취급해도 되는" 상태인지. 문턱을 넘기 전에는 겉으로(HeldElementId) 전혀
    /// 드러내지 않는다 — 판정 규칙과 잔상 표시가 항상 같은 기준을 쓰게 하기 위해.</summary>
    private bool IsPastMinHoldThreshold =>
        _heldElementId is not null &&
        _conductor.SongPositionSeconds - _heldPressSeconds >= TickIntervalSeconds * MinHoldRatio;

    /// <summary>지금 누르고 있는 노트가 MinHoldRatio 문턱을 넘겨 롱노트로 취급되는
    /// 중이면 그 원소 ID, 아니면(아직 안 눌렀거나 문턱 전이거나) null. RhythmRing이
    /// 이 값으로 홀드 잔상을 그리므로, 문턱 전엔 잔상도 안 나타난다 — "0.6칸 전엔
    /// 전부 단일 노트"라는 규칙을 판정과 시각 표시가 똑같이 따른다.</summary>
    public string? HeldElementId => IsPastMinHoldThreshold ? _heldElementId : null;

    /// <summary>지금 누르고 있는 롱노트가 실제로 눌린 순간의 라벨(반올림 안 함) —
    /// HeldElementId가 null이 아닐 때만 의미 있음. JudgmentMade 점과 같은 기준(그
    /// 순간의 실제 라벨)이라 잔상이 그 점에서 끊김 없이 이어져 그려진다.</summary>
    public double HeldStartLabel => _heldPressLabel;

    public override void _Ready()
    {
        _conductor = GetNode<Conductor>("/root/Conductor");
        _inputBuffer = GetNode<InputBuffer>("/root/InputBuffer");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _controller = GetParent<FpsController>();
        _projectileScene = ProjectileScene ?? GD.Load<PackedScene>("res://scenes/projectile.tscn");
        _fireTornadoScene = FireTornadoScene ?? GD.Load<PackedScene>("res://scenes/fire_tornado.tscn");
        _fireAuraScene = FireAuraScene ?? GD.Load<PackedScene>("res://scenes/fire_aura.tscn");
        _fireLaserScene = FireLaserScene ?? GD.Load<PackedScene>("res://scenes/fire_laser.tscn");

        _inputBuffer.ElementInput += OnElementInput;
        _inputBuffer.ElementReleased += OnElementReleased;
        _conductor.MeasureTail += OnMeasureTail;
    }

    public override void _ExitTree()
    {
        // InputBuffer/Conductor는 Autoload라 씬이 바뀌어도 안 죽는다 — 여기서 구독
        // 해제 안 하면 죽은 씬의 PlayerCombat이 계속 시그널에 매달려 있다가, 다음
        // 클릭 때 죽은 카메라를 참조하려고 해서 예외를 던지고, 그 뒤에 등록된(현재
        // 씬의) 핸들러까지 통째로 실행이 끊긴다.
        _inputBuffer.ElementInput -= OnElementInput;
        _inputBuffer.ElementReleased -= OnElementReleased;
        _conductor.MeasureTail -= OnMeasureTail;
    }

    private int SlotForLabel(double measureLabel) =>
        Mathf.RoundToInt((float)measureLabel * SheetMusic.TicksPerBeat) % _measureInputs.Length;

    private void OnElementInput(string elementId)
    {
        double measureLabel = _conductor.GetMeasureLabel();
        int slot = SlotForLabel(measureLabel);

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

        _measureInputs[slot] = new BeatNote(elementId, NoteKind.Single);
        _measureOffsets[slot] = offsetSeconds;

        // 일단 Single로 기록해두고 "누르고 있는 중" 상태로 표시 — 얼마나 오래
        // 누르고 있다 떼는지는 EndHoldIfInProgress(놓는 순간)에서 판가름한다.
        _heldElementId = elementId;
        _heldStartSlot = slot;
        _heldPressLabel = measureLabel;
        _heldPressSeconds = _conductor.SongPositionSeconds;

        bool isOnBeat = slot % SheetMusic.TicksPerBeat == 0; // 정박(0/1/2/3)만. 나머지는 엇박(.5), 콤보 전용.
        if (isOnBeat && grade is InputGrade.Perfect or InputGrade.Great)
            FireProjectile(elementId);
    }

    private void OnElementReleased(string elementId)
    {
        if (_heldElementId != elementId)
            return; // 지금 진행 중인 롱노트와 다른 손을 뗀 거면 무관

        EndHoldIfInProgress(_conductor.GetMeasureLabel());
    }

    /// <summary>누르고 있던 노트를 놓는(또는 강제로 끊는) 시점에 딱 한 번 불러서
    /// 롱노트였는지 아닌지를 여기서 판가름한다 — 눈금 경계를 넘었는지가 아니라,
    /// 실제로 얼마나 오래(초) 눌렀는지가 기준이다.
    ///
    /// 1) MinHoldRatio(눈금 간격 대비 비율)보다 짧게 눌렀다 뗐으면 롱노트 시도로도
    ///    안 치고 그냥 단일 노트로 남긴다 — 이게 "단일 노트가 실수로 롱노트로
    ///    판정되는" 걸 막는 지점.
    /// 2) 그보다 오래 눌렀으면, 놓은 시점의 눈금(SlotForLabel)까지 시작 눈금
    ///    다음부터 전부 Hold로 채워서 롱노트로 확정한다. 이미 다른 입력이 있는
    ///    눈금을 만나면 거기서 멈춘다.
    /// 3) 마지막으로 채운 눈금은 "그 눈금의 이상적 위치에서 몇 초 벗어나서
    ///    놨는지"로 채점(단일 노트의 누른 시점 판정과 같은 SlotTimingWindow, 단
    ///    완전히 별도의 ms 값)한다. Miss면 HoldEnd로 승격하지 않고 Hold인 채로
    ///    남겨서 악보가 기대하는 HoldEnd와 어긋나 매치가 자연히 실패하게 한다.</summary>
    private void EndHoldIfInProgress(double releaseLabel)
    {
        if (_heldElementId is null)
            return;

        int endSlot = SlotForLabel(releaseLabel);

        int lastFilled = _heldStartSlot;
        if (IsPastMinHoldThreshold)
        {
            for (int i = _heldStartSlot + 1; i <= endSlot; i++)
            {
                if (_slotClaimed[i])
                    break; // 이미 다른 입력이 있는 눈금 — 여기서 롱노트를 멈춘다.
                _slotClaimed[i] = true;
                _measureInputs[i] = new BeatNote(_heldElementId, NoteKind.Hold);
                lastFilled = i;
            }
        }

        if (lastFilled == _heldStartSlot)
        {
            // 짧게 눌렀다 뗐거나(MinHoldRatio 미달), 다음 눈금이 이미 막혀 있었다 —
            // 어느 쪽이든 롱노트가 아니라 시작 눈금의 단일 노트 판정 그대로 남긴다.
            _heldElementId = null;
            return;
        }

        if (_measureInputs[_heldStartSlot] is { Kind: NoteKind.Single } startNote)
            _measureInputs[_heldStartSlot] = startNote with { Kind = NoteKind.HoldStart };

        double offsetSeconds = LabelOffsetSeconds(releaseLabel, lastFilled);
        var timingWindow = SlotTimingWindow.FromBeatRatios(
            _conductor.SecondsPerBeat, SheetMusic.TickCount,
            PerfectToleranceRatio, GreatToleranceRatio, GoodToleranceRatio);
        var grade = timingWindow.Grade(offsetSeconds);
        _measureOffsets[lastFilled] = offsetSeconds;

        if (_measureInputs[lastFilled] is { Kind: NoteKind.Hold } lastNote && grade != InputGrade.Miss)
            _measureInputs[lastFilled] = lastNote with { Kind = NoteKind.HoldEnd };

        // 잔상 시작점은 이상적 눈금이 아니라 실제로 눌린 라벨(_heldPressLabel) —
        // JudgmentMade가 찍은 단일 노트 점과 정확히 같은 자리라 끊김 없이 이어진다.
        EmitSignal(SignalName.HoldNoteEnded, _heldElementId!, _heldPressLabel, releaseLabel, grade.ToString());
        _heldElementId = null;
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
        // 마디가 끝나는데 아직 뭔가 누르고 있으면(뗄 새 없이 마디 경계를 맞은 경우)
        // 지금 이 순간을 놓은 시점으로 간주해 판정하고 홀드 상태를 정리한다 — 다음
        // 마디로 새어나가지 않도록. EndHoldIfInProgress 자체가 _heldElementId null
        // 체크를 하므로 여기선 그냥 호출만 하면 된다.
        EndHoldIfInProgress(_conductor.GetMeasureLabel());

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
            if (sheet.Beats[i] is not { } note)
                continue;
            double label = i / (double)SheetMusic.TicksPerBeat;
            double ms = (_measureOffsets[i] ?? 0.0) * 1000.0;
            details += $" | 박자{label}({note.ElementId}/{note.Kind}): {ms:+0.0;-0.0;0.0}ms";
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
            case "fire_laser":
                SpawnFireLaser();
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

    /// <summary>몸(FpsController)이 아니라 카메라의 자식으로 붙인다 — 몸 회전은
    /// 마우스 좌우(Y축)만 따라가지만, 카메라는 상하 회전(피치)까지 갖고 있어서
    /// (FpsController.Camera.RotateX) 이렇게 붙여야 레이저가 조준선(크로스헤어)을
    /// 그대로 따라 자유롭게(좌우뿐 아니라 위아래로도) 움직인다. 씬 트리를 통해
    /// 위치/회전을 전부 상속받으므로 별도 자전 로직은 여전히 필요 없다 — 시전 후
    /// 조준을 돌리면 정면(-Z) 방향으로 긴 막대가 그 방향을 그대로 따라 휩쓴다
    /// (fire_laser.tscn 참고, 끝단에 사거리를 보여주는 마커가 달려 있다).
    ///
    /// LaserMuzzleOffset으로 카메라 정중앙 축에서 살짝 비켜서(HandOrbs의 오른손
    /// 구체와 같은 자리, 총기 뷰모델처럼) 시작점을 둔다 — 위치·방향이 둘 다 카메라와
    /// 정확히 일치하면(Vector3.Zero) 고개를 돌려도 화면상 위치가 안 변해서 화면에
    /// 붙은 스티커처럼 보이는 문제가 있었다. 살짝 비켜두면 조준점(화면 중앙)으로
    /// 수렴하는 대각선으로 보여서 원근감이 생긴다.</summary>
    private static readonly Vector3 LaserMuzzleOffset = new(0.3f, -0.25f, 0f);

    private void SpawnFireLaser()
    {
        if (!_gameManager.TryGetElement("fire", out var fire) || !_gameManager.TryGetElement("wind", out var wind))
            return;

        double tickDamage = DamageCalculator.DualElementDamage(fire, wind);

        var laser = _fireLaserScene.Instantiate<FireLaser>();
        laser.Configure(tickDamage, "fire");
        _controller.Camera.AddChild(laser);
        laser.Position = LaserMuzzleOffset;

        GD.Print("[PlayerCombat] 불 레이저 발동!");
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
