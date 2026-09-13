using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Core.Combat;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Player;

/// <summary>InputBuffer(Autoload)의 클릭 시그널을 받아 눈금(정박/엇박) 대비 오차로
/// 등급(Perfect/Great/Miss)을 매기고 SkillCaster로 넘긴다.
///
/// 판정창은 고정 ms가 아니라 BPM 비례(SlotTimingWindow.FromBeatRatios)로 정한다 —
/// 무기 BPM이 올라갈수록 눈금 간격이 좁아지므로, 고정 ms를 쓰면 그 간격보다 판정창이
/// 넓어져 Miss가 원천적으로 안 나오는 무기가 생길 수 있다.
///
/// 등급은 발사 여부를 막지 않는다 — Miss여도 공격은 항상 나가고, grade는
/// DamageCalculator.GradeDamageMultiplier로 데미지에만 반영된다. 등급 자체는
/// JudgmentMade로 내보내(리듬 UI 피드백용) _measureInputs 콤보 기록에도 쓴다.
///
/// 좌클릭(기본 공격, 단일 노트)과 우클릭(차지 공격, 롱노트)은 비대칭 역할을 맡는다:
/// 1) 좌클릭: 누르는 즉시 가장 가까운 눈금에서 판정하고, 등급과 무관하게 바로
///    기본 공격을 발동한다(OnBasicAttackPressed). 8눈금 전부가 대상.
/// 2) 우클릭: 누르고 있는 동안이 차지고, 뗄 때(또는 마디 끝) 실제로 얼마나 오래
///    눌렀는지를 본다(OnChargeAttackReleased/EndChargeIfInProgress) —
///    MinHoldRatio보다 짧으면 차지 자체가 미완성으로 무산된다(발사를 막는 유일한
///    경우 — 등급 문제가 아니라 "충분히 차지했는지"의 문제). 문턱만 넘기면 등급과
///    무관하게 항상 발사되고, 등급은 데미지 배율에만 반영된다.
///
/// 콤보는 장착 무기 하나로 WeaponSheetMusicLibrary를 조회해 발동한다(OnMeasureTail).
/// 매칭 알고리즘(SheetMusicMatcher.Match)과 스킬 발동 경로(SkillCaster.TriggerSkill)는
/// Slots 목록만 받으면 되도록 일반화되어 있다. 무기 콤보 예시: 산탄총의 "산탄 강화"
/// (shotgun_boost) — 단일 → 롱 × 3 패턴을 마디 안에 맞추면 재발동마다 데미지 배율
/// 단계가 오르는 중첩형 버프(SkillCaster의 StackingSkillBuff 참고).
///
/// "언제, 얼마나 잘 쳤는지" 판정/눈금 추적은 이 클래스가, "그래서 실제로 뭐가
/// 나가는지"(투사체/스킬 이펙트 스폰, 데미지 계산)는 SkillCaster가 맡는다 — 판정
/// 로직이 스킬별 스폰 디테일에 묻히지 않게 분리했다. Export 수치는 이 노드에 두고
/// _Ready에서 SkillCaster에 넘긴다.</summary>
public partial class PlayerCombat : Node
{
    [Export] public PackedScene? ProjectileScene;
    [Export] public PackedScene? ShotgunMineScene;
    /// <summary>산탄총 펠릿/지뢰가 실제로 스폰되는 지점 — 카메라 기준 고정 거리가
    /// 아니라 ShotgunViewModel의 총구(두 총열 사이) Marker3D를 그대로 따라간다.
    /// 발사 방향(조준)은 그대로 카메라 정면을 쓰므로 모델 각도/반동 킥이 조준
    /// 정확도에 영향을 주지 않고, 스폰 위치만 총구에서 자연스럽게 이어져 보인다.</summary>
    [Export] public NodePath MuzzlePointPath = "Camera3D/ShotgunViewModel/Model/BarrelHinge/MuzzlePoint";
    /// <summary>눈금 간 최대 도달 가능 오차(secondsPerBeat / 16) 대비 비율(0~1).
    /// 1을 넘으면 그 등급이 사실상 항상 나와버리니 넘기지 말 것 — SlotTimingWindow.FromBeatRatios 참고.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public double PerfectToleranceRatio = 0.35;
    /// <summary>Miss가 되는 경계 — 2026-08-14 재수정: "good를 없애자... miss 비율은
    /// 그대로" 요청으로 예전 GoodToleranceRatio(0.90) 값을 그대로 물려받았다. Good
    /// 등급 자체는 폐지됐지만(Perfect/Great/Miss 3단계), 그 경계였던 값은 그대로
    /// Miss 판정 기준으로 남아 있다 — 즉 Miss가 나오는 시점은 하나도 안 바뀌었고,
    /// 예전에 "Good"이었던 범위가 이제 전부 "Great"로 흡수됐을 뿐이다.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public double GreatToleranceRatio = 0.90;

    /// <summary>눈금 하나 간격(secondsPerBeat / TickCount) 대비 비율(0~1) — 우클릭
    /// 차지 공격을 이보다 짧게 눌렀다 떼면 차지가 미완성으로 무산된다(발동 안 함).
    /// 기본값 0.7은 "0.7칸 이상 꾹 눌러야 차지 완성" 기획 — 그 전까지는 그냥 없던
    /// 일이 된다. 좌클릭(기본 공격)에는 적용되지 않는다 — 좌클릭은 항상 즉발.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")] public double MinHoldRatio = 0.7;

    /// <summary>클릭 판정이 나올 때마다 발신 — Reticle/RhythmRing이 구독.</summary>
    [Signal]
    public delegate void JudgmentMadeEventHandler(string weaponId, string grade);

    /// <summary>마디 판정에서 악보가 매치되어 스킬이 발동할 때마다 발신 —
    /// SheetMusicPanel이 구독해서 초록색으로 잠깐 번쩍인다. 콤보가 비활성화된
    /// 동안은 발신되지 않는다(OnMeasureTail 참고).</summary>
    [Signal]
    public delegate void ComboMatchedEventHandler(string skillId);

    /// <summary>마디가 끝났는데(라벨 3.7) 뭔가 입력은 있었지만 어떤 악보와도 안
    /// 맞았을 때 발신 — RhythmRing이 구독해서 빨간색으로 잠깐 번쩍인다. 콤보가
    /// 비활성화된 동안은 발신되지 않는다.</summary>
    [Signal]
    public delegate void ComboFailedEventHandler();

    /// <summary>차지 공격이 끝날 때마다(뗐거나, 마디/충돌로 강제 종료됐거나) 발신 —
    /// RhythmRing이 구독해서 방금 그 차지의 잔상(시작~끝 구간)을 마디가 끝날 때까지
    /// 화면에 남겨둔다. 좌클릭 기본 공격(즉발)은 대상이 아님 — 그건 JudgmentMade의
    /// 점 잔상으로 이미 표시됨.</summary>
    [Signal]
    public delegate void HoldNoteEndedEventHandler(string weaponId, double startLabel, double endLabel, string grade);

    private Conductor _conductor = null!;
    private InputBuffer _inputBuffer = null!;
    private GameManager _gameManager = null!;
    private FpsController _controller = null!;
    private SkillCaster _skillCaster = null!;

    /// <summary>이번 마디의 8개 눈금(0, 0.5, 1, ... 3.5)에 입력된 무기/노트 종류.
    /// 마디가 끝날 때마다(MeasureTail) 전부 비운다. 콤보가 비활성화된 지금도 계속
    /// 기록해둔다 — 나중에 무기별 콤보를 다시 연결할 때 바로 쓸 수 있게.</summary>
    private readonly BeatNote?[] _measureInputs = new BeatNote?[SheetMusic.TickCount];

    /// <summary>이번 마디에 각 눈금이 이미 한 번 판정을 받았는지. 마구 클릭해서 같은
    /// 눈금을 여러 번 노려보는 걸 막기 위해 — 한 눈금당 딱 한 번(Miss든 아니든)만
    /// 채점하고, 그 뒤 같은 눈금을 향한 클릭은 전부 무시한다. 좌/우클릭이 같은 눈금을
    /// 동시에 노려도 마찬가지로 하나만 인정된다.</summary>
    private readonly bool[] _slotClaimed = new bool[SheetMusic.TickCount];

    /// <summary>지금 차지 중인(아직 안 뗀) 우클릭의 무기 ID — 없으면 null. 좌클릭
    /// (기본 공격)은 즉발이라 이 상태를 전혀 거치지 않는다. RhythmRing이 폴링해서
    /// 차지 중인 동안의 잔상(꼬리)을 그리는 데도 쓴다(HeldWeaponId/HeldStartLabel).</summary>
    private string? _heldWeaponId;

    /// <summary>_heldWeaponId가 눌린 눈금 인덱스 — 차지가 MinHoldRatio를 넘기면
    /// 여기서부터 눈금을 채워나간다(판정용, 이산적인 슬롯 인덱스).</summary>
    private int _heldStartSlot;

    /// <summary>_heldWeaponId가 눌린 순간의 실제(반올림 안 된) 라벨 — 판정에 쓰는
    /// _heldStartSlot(이상적 눈금 위치로 반올림된 값)과는 다르다. RhythmRing이
    /// JudgmentMade로 찍는 점도 정확히 이 값(그 순간의 실제 라벨)을 쓰므로, 차지
    /// 잔상의 시작점을 이 값으로 맞춰야 그 점과 잔상이 끊김 없이 이어져 보인다.</summary>
    private double _heldPressLabel;

    /// <summary>_heldWeaponId가 눌린 시점의 Conductor 곡 재생 위치(초) — 놓는
    /// 시점에서 이 값과의 차이로 "실제로 얼마나 오래 눌렀는지"(MinHoldRatio 비교
    /// 기준)를 잰다.</summary>
    private double _heldPressSeconds;

    /// <summary>눈금 하나의 실제 시간 간격(초) — 8개 눈금(TickCount)이 정확히
    /// SecondsPerBeat 하나를 나눠 쓰므로 SecondsPerBeat / TickCount.</summary>
    private double TickIntervalSeconds => _conductor.SecondsPerBeat / SheetMusic.TickCount;

    /// <summary>지금 누르고 있는 차지가 MinHoldRatio 문턱을 이미 넘겨서 "차지가
    /// 완성된 걸로 쳐도 되는" 상태인지. 문턱을 넘기 전에는 겉으로(HeldWeaponId)
    /// 전혀 드러내지 않는다 — 판정 규칙과 잔상 표시가 항상 같은 기준을 쓰게 하기 위해.</summary>
    private bool IsPastMinHoldThreshold =>
        _heldWeaponId is not null &&
        _conductor.SongPositionSeconds - _heldPressSeconds >= TickIntervalSeconds * MinHoldRatio;

    /// <summary>지금 차지 중인 우클릭이 MinHoldRatio 문턱을 넘겨 "차지 완성"으로
    /// 취급되는 중이면 그 무기 ID, 아니면(아직 안 눌렀거나 문턱 전이거나) null.
    /// RhythmRing이 이 값으로 차지 잔상을 그리므로, 문턱 전엔 잔상도 안 나타난다.</summary>
    public string? HeldWeaponId => IsPastMinHoldThreshold ? _heldWeaponId : null;

    /// <summary>지금 차지 중인 우클릭이 실제로 눌린 순간의 라벨(반올림 안 함) —
    /// HeldWeaponId가 null이 아닐 때만 의미 있음. JudgmentMade 점과 같은 기준(그
    /// 순간의 실제 라벨)이라 잔상이 그 점에서 끊김 없이 이어져 그려진다.</summary>
    public double HeldStartLabel => _heldPressLabel;

    /// <summary>지금 우클릭 차지 중이면 그 경과 시간(초), 아니면 0 — HeldWeaponId와
    /// 달리 MinHoldRatio 문턱 이전부터 값이 올라간다. ShotgunViewModel이 폴링해서
    /// 차지 시간에 비례해 총열이 달아오르는 이펙트를 내는 데 쓴다.</summary>
    public double ChargeHeldSeconds => _heldWeaponId is not null
        ? _conductor.SongPositionSeconds - _heldPressSeconds
        : 0.0;

    /// <summary>지금 살아있는 버프 전부(등록 순) — SkillCaster가 들고 있는 BuffTracker
    /// 상태를 그대로 노출. BuffBar UI가 폴링해서 아이콘(네모 칸) + 지속시간 바로
    /// 한 줄에 그린다(2026-08-14 사용자 요청 — 산탄 강화가 첫 예시).</summary>
    public IReadOnlyList<BuffDisplay> ActiveBuffs => _skillCaster.ActiveBuffs;

    /// <summary>지금 유효한 산탄 강화 단계(0=비활성, 1~3) — AmmoHud가 폴링해서 잔탄
    /// 아이콘 주변에 단계별 불타는 오라를 그리는 데 쓴다(2026-08-14 사용자 요청:
    /// "강화 단계에 따라, 충전된 탄 주변에 불타는 듯한 이펙트를 넣어줘" → 정정:
    /// "탄 주변 아니야. 잔탄 아이콘 주변이야").</summary>
    public int ShotgunBoostTier => _skillCaster.ShotgunBoostTier;

    /// <summary>산탄총 잔탄/최대 탄약/재장전 상태 — SkillCaster가 들고 있는
    /// AmmoMagazine을 그대로 노출. AmmoHud가 폴링해서 ▷ 아이콘 세로 나열과
    /// "reloading..." + 진행 바를 그린다(2026-08-14 사용자 요청, "산탄총에서만
    /// 특수 UI").</summary>
    public int ShotgunAmmo => _skillCaster.ShotgunAmmo;
    public int ShotgunMaxAmmo => _skillCaster.ShotgunMaxAmmo;
    public bool IsShotgunReloading => _skillCaster.IsShotgunReloading;
    public double ShotgunReloadRemainingRatio => _skillCaster.ShotgunReloadRemainingRatio;
    /// <summary>이번 재장전의 실제 총 시간/삽탄 사이클 수/사이클당 고정 시간/
    /// 열기·닫기·펌프 기준 고정 시간 — ShotgunViewModel이 삽탄 애니메이션 반복
    /// 횟수와 각 구간 재생 속도를 여기 맞춘다.</summary>
    public double ShotgunReloadTotalSeconds => _skillCaster.ShotgunReloadTotalSeconds;
    public int ShotgunReloadCyclesTotal => _skillCaster.ShotgunReloadCyclesTotal;
    public double ShotgunReloadBreakOpenSeconds => _skillCaster.ShotgunReloadBreakOpenSeconds;
    public double ShotgunReloadCloseSeconds => _skillCaster.ShotgunReloadCloseSeconds;
    public double ShotgunReloadPumpBaselineSeconds => _skillCaster.ShotgunReloadPumpBaselineSeconds;
    public double ShotgunReloadInsertCycleSeconds => _skillCaster.ShotgunReloadInsertCycleSeconds;

    /// <summary>다음 한 발이 "지뢰탄" 콤보로 충전돼 있는지 — AmmoHud가 폴링해서
    /// 다음 발사될 탄약 아이콘을 빨간색으로 표시한다(2026-08-14 사용자 요청).</summary>
    public bool IsShotgunMineCharged => _skillCaster.IsShotgunMineCharged;

    /// <summary>산탄 난사가 지금 활성 상태인지 — AmmoHud가 폴링해서 잔탄 아이콘도
    /// 불타는 듯한 색으로 깜빡이게 한다(2026-08-14 사용자 요청).</summary>
    public bool IsShotgunSprayActive => _skillCaster.IsShotgunSprayActive;

    /// <summary>지금 진행 중인 재장전이 난사 직후의 "과열" 재장전인지 — AmmoHud가
    /// 폴링해서 잔탄 아이콘 옆에 연기 이펙트를 보여준다(2026-08-14 사용자 요청).</summary>
    public bool IsShotgunOverheated => _skillCaster.IsShotgunOverheated;

    public override void _Ready()
    {
        _conductor = GetNode<Conductor>("/root/Conductor");
        _inputBuffer = GetNode<InputBuffer>("/root/InputBuffer");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _controller = GetParent<FpsController>();
        var muzzlePoint = _controller.GetNode<Node3D>(MuzzlePointPath);
        _skillCaster = new SkillCaster(_controller, _gameManager, _conductor,
            ProjectileScene ?? GD.Load<PackedScene>("res://scenes/projectile.tscn"),
            ShotgunMineScene ?? GD.Load<PackedScene>("res://scenes/shotgun_mine.tscn"),
            muzzlePoint);

        _inputBuffer.BasicAttackPressed += OnBasicAttackPressed;
        _inputBuffer.ChargeAttackPressed += OnChargeAttackPressed;
        _inputBuffer.ChargeAttackReleased += OnChargeAttackReleased;
        _inputBuffer.ReloadPressed += OnReloadPressed;
        _conductor.MeasureTail += OnMeasureTail;
    }

    /// <summary>매 프레임 SkillCaster.Tick을 불러준다 — "산탄 난사" 같은 지속시간
    /// 동안 자동으로 발사하는 스킬은 클릭 신호가 아니라 시간 경과로 발동해야 해서,
    /// SkillCaster(Node가 아님)가 스스로 매 프레임을 못 받는 대신 이 Node가 대신
    /// 받아 넘겨준다(2026-08-14 사용자 요청 — "산탄 난사" 스킬).</summary>
    public override void _Process(double delta)
    {
        _skillCaster.Tick(_conductor.SongPositionSeconds);
    }

    public override void _ExitTree()
    {
        // InputBuffer/Conductor는 Autoload라 씬이 바뀌어도 안 죽는다 — 여기서 구독
        // 해제 안 하면 죽은 씬의 PlayerCombat이 계속 시그널에 매달려 있다가, 다음
        // 클릭 때 죽은 카메라를 참조하려고 해서 예외를 던지고, 그 뒤에 등록된(현재
        // 씬의) 핸들러까지 통째로 실행이 끊긴다.
        _inputBuffer.BasicAttackPressed -= OnBasicAttackPressed;
        _inputBuffer.ChargeAttackPressed -= OnChargeAttackPressed;
        _inputBuffer.ChargeAttackReleased -= OnChargeAttackReleased;
        _inputBuffer.ReloadPressed -= OnReloadPressed;
        _conductor.MeasureTail -= OnMeasureTail;
    }

    private void OnReloadPressed(string weaponId) => _skillCaster.RequestReload(weaponId);

    private int SlotForLabel(double measureLabel) =>
        Mathf.RoundToInt((float)measureLabel * SheetMusic.TicksPerBeat) % _measureInputs.Length;

    /// <summary>좌클릭 — 기본 공격(단일 노트). 누르는 즉시 가장 가까운 눈금에서
    /// 판정하고, Perfect/Great면 그 자리에서 바로 무기의 기본 공격을 발동한다.
    /// 예전(정박만 인정) 과 달리 8눈금 전부가 대상이다 — 콤보가 엇박을 따로 예약해둘
    /// 필요가 없어졌기 때문.
    ///
    /// 산탄총 재장전 중이면(IsShotgunReloading) 판정도, 콤보용 기록도 전혀 하지 않고
    /// 그냥 무시한다(2026-08-14 사용자 요청: "재장전 중에는 공격이 불가능해.
    /// 콤보에도 입력 안됨.") — 지금은 산탄총에만 재장전 개념이 있어 이 조건이
    /// 곧 "재장전 중"의 전부다. 산탄 난사가 활성 상태일 때도 마찬가지로 막는다
    /// (2026-08-14 사용자 요청: "난사 완성 후에는 공격 불가능(자동 공격만 하기)여야
    /// 해" — 콤보 완성 직후 빠르게 수동 클릭하면 자동 연사와 겹쳐서 탄이 새는
    /// 문제가 있었다).</summary>
    private void OnBasicAttackPressed(string weaponId)
    {
        if (_skillCaster.IsShotgunReloading || _skillCaster.IsShotgunSprayActive)
            return;

        double measureLabel = _conductor.GetMeasureLabel();
        int slot = SlotForLabel(measureLabel);

        if (_slotClaimed[slot])
            return; // 이 눈금은 이번 마디에 이미 판정 끝 — 마구 클릭으로 다시 노려도 소용없음
        _slotClaimed[slot] = true;

        double offsetSeconds = LabelOffsetSeconds(measureLabel, slot);
        var timingWindow = SlotTimingWindow.FromBeatRatios(
            _conductor.SecondsPerBeat, SheetMusic.TickCount,
            PerfectToleranceRatio, GreatToleranceRatio);
        var grade = timingWindow.Grade(offsetSeconds);
        EmitSignal(SignalName.JudgmentMade, weaponId, grade.ToString());

        if (grade != InputGrade.Miss)
        {
            _measureInputs[slot] = new BeatNote(weaponId, NoteKind.Single);
        }

        // 판정과 무관하게 항상 발사 — 데미지 배율만 grade를 따라간다(클래스 doc 참고).
        _skillCaster.FireBasicAttack(weaponId, grade);
    }

    /// <summary>우클릭 누름 — 차지 시작. 발동은 여기서 하지 않는다. 놓는 순간
    /// (OnChargeAttackReleased)에 실제로 얼마나 오래 눌렀는지를 보고 차지 공격
    /// 발동 여부를 가른다. 시작 눈금도 다른 입력과 마찬가지로 한 번 판정/기록해
    /// 두되(그래야 나중에 롱노트 눈금 채우기가 시작점을 알 수 있음), 발동은 절대
    /// 여기서 일으키지 않는다.
    ///
    /// 재장전 중이거나 산탄 난사가 활성 상태면 OnBasicAttackPressed와 마찬가지로
    /// 아예 시작하지 않는다(2026-08-14 사용자 요청: "난사 완성 후에는 공격
    /// 불가능") — 차지를 시작할 수 있게 두면 놓는 순간(그 사이 상태가 바뀌었을
    /// 수도 있음) 판정/기록이 일어나 버려서 "그동안 콤보 입력도 안 됨" 규칙이
    /// 새는 구멍이 된다.</summary>
    private void OnChargeAttackPressed(string weaponId)
    {
        if (_skillCaster.IsShotgunReloading || _skillCaster.IsShotgunSprayActive)
            return;
        if (_heldWeaponId is not null)
            return; // 이미 차지 중 — 방어적 가드(같은 무기를 두 손으로 또 누를 수 없음).

        double measureLabel = _conductor.GetMeasureLabel();
        int slot = SlotForLabel(measureLabel);

        if (_slotClaimed[slot])
            return;
        _slotClaimed[slot] = true;

        double offsetSeconds = LabelOffsetSeconds(measureLabel, slot);
        var timingWindow = SlotTimingWindow.FromBeatRatios(
            _conductor.SecondsPerBeat, SheetMusic.TickCount,
            PerfectToleranceRatio, GreatToleranceRatio);
        var grade = timingWindow.Grade(offsetSeconds);
        EmitSignal(SignalName.JudgmentMade, weaponId, grade.ToString());

        if (grade != InputGrade.Miss)
        {
            _measureInputs[slot] = new BeatNote(weaponId, NoteKind.Single);
        }

        _heldWeaponId = weaponId;
        _heldStartSlot = slot;
        _heldPressLabel = measureLabel;
        _heldPressSeconds = _conductor.SongPositionSeconds;
    }

    private void OnChargeAttackReleased(string weaponId)
    {
        if (_heldWeaponId != weaponId)
            return; // 지금 진행 중인 차지와 다른 무기면 무관(발생할 일은 없지만 방어적으로).

        EndChargeIfInProgress(_conductor.GetMeasureLabel());
    }

    /// <summary>차지를 놓는(또는 마디 자동 초기화로 강제로 끊는, 2026-08-14 사용자
    /// 요청 — 3.7 마디 초기화도 손을 뗀 것과 동일한 판정을 받아야 함) 시점에 딱
    /// 한 번 불러서 실제로 차지 공격을 발동시킬지를 여기서 가른다 — 눈금 경계를
    /// 넘었는지가 아니라, 실제로 얼마나 오래(초) 눌렀는지가 기준이다.
    ///
    /// 1) MinHoldRatio(눈금 간격 대비 비율)보다 짧게 눌렀다 뗐으면 차지가 미완성으로
    ///    그냥 무산된다 — 좌클릭이 이미 즉발 기본 공격을 맡고 있으므로 여기서 단일
    ///    노트로 대체 발동하지 않는다. 이 판단은 반드시 실제 경과 시간
    ///    (IsPastMinHoldThreshold)만으로 내린다 — 예전엔 "다음 눈금을 실제로
    ///    채웠는지"(아래 루프의 lastFilled 변화 여부)로 대신 판단했는데, 시작
    ///    눈금과 놓는 시점이 반올림으로 같은 눈금에 몰리면(예: 마지막 눈금 3.5
    ///    직후에 눌러서 3.7 마디 자동 초기화를 맞는 경우) 실제로는 MinHoldRatio를
    ///    채웠는데도 다음 눈금이 없어서 "미완성"으로 오판되는 버그가 있었다 — 그
    ///    경우 3.7 초기화가 그냥 조용히 씹혀서 손을 뗀 것과 다른 취급을 받았다.
    /// 2) 완성됐으면, 놓은 시점의 눈금(SlotForLabel)까지 시작 눈금 다음부터 전부
    ///    Hold로 채워서 롱노트로 확정한다(다음 눈금이 없어도 시작 눈금 자체로 채점).
    ///    이미 다른 입력이 있는 눈금을 만나면 거기서 멈춘다.
    /// 3) 마지막으로 채운 눈금은 "그 눈금의 이상적 위치에서 몇 초 벗어나서 놨는지"로
    ///    채점한다. 등급과 무관하게 차지 공격은 항상 발동한다 — Miss여도 발사되고,
    ///    데미지 배율만 grade를 따라 줄어든다(SkillCaster.FireChargeAttack 참고).</summary>
    private void EndChargeIfInProgress(double releaseLabel)
    {
        if (_heldWeaponId is null)
            return;

        if (!IsPastMinHoldThreshold)
        {
            // 너무 짧게 눌렀다 뗌 — 차지 미완성, 발동하지 않고 조용히 정리한다.
            //
            // 버그 수정(2026-08-18, "우클릭을 단일 클릭처럼 누르면 롱노트가 아니라
            // 단일 노트로 판정이 되더라고. 우클릭은 오직 롱노트만 되게 해줘"):
            // OnChargeAttackPressed가 눌린 순간 나중에 Hold로 승격시킬 자리표시자로
            // _measureInputs[_heldStartSlot]에 NoteKind.Single을 임시로 넣어두는데
            // (382행 근처에서 이 자리를 찾아 HoldStart로 바꿈), 여기서 미완성으로
            // 끝나면 그 승격이 일어나지 않아 임시 Single 기록이 그대로 남아있었다 —
            // 즉 우클릭을 짧게 탭하면 실제로는 아무 것도 발동 안 하는데도 콤보
            // 판정 그리드에는 "좌클릭 단일 노트"처럼 기록돼 버그를 냈다. 여기서
            // 그 임시 기록을 지워서, 미완성 차지는 콤보 판정에서도 완전히
            // 없었던 일이 되게 한다(_slotClaimed는 그대로 둬 — 이번 마디에
            // 이 눈금은 이미 소모됐다는 규칙은 유지).
            _measureInputs[_heldStartSlot] = null;
            _heldWeaponId = null;
            return;
        }

        int endSlot = SlotForLabel(releaseLabel);
        int lastFilled = _heldStartSlot;
        for (int i = _heldStartSlot + 1; i <= endSlot; i++)
        {
            if (_slotClaimed[i])
                break; // 이미 다른 입력이 있는 눈금 — 여기서 차지를 멈춘다.
            _slotClaimed[i] = true;
            _measureInputs[i] = new BeatNote(_heldWeaponId, NoteKind.Hold);
            lastFilled = i;
        }

        if (lastFilled != _heldStartSlot && _measureInputs[_heldStartSlot] is { Kind: NoteKind.Single } startNote)
            _measureInputs[_heldStartSlot] = startNote with { Kind = NoteKind.HoldStart };

        double offsetSeconds = LabelOffsetSeconds(releaseLabel, lastFilled);
        var timingWindow = SlotTimingWindow.FromBeatRatios(
            _conductor.SecondsPerBeat, SheetMusic.TickCount,
            PerfectToleranceRatio, GreatToleranceRatio);
        var grade = timingWindow.Grade(offsetSeconds);

        if (lastFilled != _heldStartSlot && _measureInputs[lastFilled] is { Kind: NoteKind.Hold } lastNote && grade != InputGrade.Miss)
            _measureInputs[lastFilled] = lastNote with { Kind = NoteKind.HoldEnd };

        string weaponId = _heldWeaponId!;

        // 잔상 시작점은 이상적 눈금이 아니라 실제로 눌린 라벨(_heldPressLabel) —
        // JudgmentMade가 찍은 점과 정확히 같은 자리라 끊김 없이 이어진다.
        EmitSignal(SignalName.HoldNoteEnded, weaponId, _heldPressLabel, releaseLabel, grade.ToString());

        // 판정과 무관하게 항상 발사 — 데미지는 grade와 실제로 누르고 있던 시간
        // (heldSeconds, 2026-08-14 사용자 요청: "차지 시간에 비례해서 데미지가
        // 강해져야 해")을 따라간다.
        double heldSeconds = _conductor.SongPositionSeconds - _heldPressSeconds;
        _skillCaster.FireChargeAttack(weaponId, grade, heldSeconds);

        _heldWeaponId = null;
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
        // 마디가 끝나는데 아직 차지 중이면(뗄 새 없이 마디 경계를 맞은 경우) 지금
        // 이 순간을 놓은 시점으로 간주해 판정하고 상태를 정리한다 — 다음 마디로
        // 새어나가지 않도록. EndChargeIfInProgress 자체가 _heldWeaponId null
        // 체크를 하므로 여기선 그냥 호출만 하면 된다.
        EndChargeIfInProgress(_conductor.GetMeasureLabel());

        // 콤보는 이제 왼손/오른손 원소 페어가 아니라 장착 무기 하나로 조회한다
        // (WeaponSheetMusicLibrary, 2026-08-14 사용자 요청 — 산탄총 첫 콤보 "산탄
        // 강화" 추가). 매칭 알고리즘(SheetMusicMatcher)과 스킬 발동 경로
        // (SkillCaster.TriggerSkill)는 예전 원소 콤보 때 그대로다 — Slots 목록만
        // 넘기면 되도록 Match 시그니처를 일반화해뒀다.
        var preset = WeaponSheetMusicLibrary.Find(_gameManager.EquippedWeaponId);
        var matched = SheetMusicMatcher.Match(preset?.Slots, _measureInputs);
        if (matched is not null)
        {
            EmitSignal(SignalName.ComboMatched, matched.SkillId);
            _skillCaster.TriggerSkill(matched.SkillId);
        }
        else if (System.Array.Exists(_measureInputs, i => i is not null))
        {
            EmitSignal(SignalName.ComboFailed);
        }

        System.Array.Clear(_measureInputs, 0, _measureInputs.Length);
        System.Array.Clear(_slotClaimed, 0, _slotClaimed.Length);
    }
}
