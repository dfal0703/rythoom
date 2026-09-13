using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Core.Combat;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Player;

/// <summary>InputBuffer(Autoload)의 클릭 시그널을 받아 눈금(정박/엇박) 대비 오차로
/// 등급(Perfect/Great/Miss)을 매기고 SkillCaster로 넘긴다. 판정창은 BPM 비례
/// (SlotTimingWindow.FromBeatRatios)라 무기 BPM이 올라가도 Miss가 원천적으로 안
/// 나오는 일이 없다. 등급은 발사 여부를 막지 않는다 — Miss여도 항상 발사되고
/// 데미지 배율에만 반영된다.
///
/// 좌클릭(기본 공격, 단일 노트)은 즉발 — 누르는 즉시 가장 가까운 눈금에서 판정하고
/// 바로 발동한다. 우클릭(차지 공격, 롱노트)은 놓는 순간(또는 마디 끝)의 실제 경과
/// 시간을 봐서, MinHoldRatio보다 짧으면 발동 자체가 무산된다(등급과 무관한 유일한
/// 발동 차단 조건).
///
/// 콤보는 장착 무기 하나로 WeaponSheetMusicLibrary를 조회해 발동한다(OnMeasureTail,
/// SheetMusicMatcher.Match → SkillCaster.TriggerSkill).
///
/// 판정/눈금 추적은 이 클래스, 실제 스폰·데미지 계산은 SkillCaster 담당 — 분리해서
/// 판정 로직이 스킬별 디테일에 묻히지 않게 한다.</summary>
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
    /// <summary>Great/Miss 경계 — 이보다 벌어지면 Miss.</summary>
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

    /// <summary>지금 살아있는 버프 전부(등록 순) — BuffBar UI가 폴링해서 아이콘 +
    /// 지속시간 바로 한 줄에 그린다.</summary>
    public IReadOnlyList<BuffDisplay> ActiveBuffs => _skillCaster.ActiveBuffs;

    /// <summary>지금 유효한 산탄 강화 단계(0=비활성, 1~3) — AmmoHud가 폴링해서 잔탄
    /// 아이콘 주변에 단계별 불타는 오라를 그린다.</summary>
    public int ShotgunBoostTier => _skillCaster.ShotgunBoostTier;

    /// <summary>산탄총 잔탄/최대 탄약/재장전 상태 — AmmoHud가 폴링해서 ▷ 아이콘 세로
    /// 나열과 "reloading..." + 진행 바를 그린다.</summary>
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
    /// 다음 발사될 탄약 아이콘을 빨간색으로 표시한다.</summary>
    public bool IsShotgunMineCharged => _skillCaster.IsShotgunMineCharged;

    /// <summary>산탄 난사가 지금 활성 상태인지 — AmmoHud가 폴링해서 잔탄 아이콘도
    /// 불타는 듯한 색으로 깜빡이게 한다.</summary>
    public bool IsShotgunSprayActive => _skillCaster.IsShotgunSprayActive;

    /// <summary>지금 진행 중인 재장전이 난사 직후의 "과열" 재장전인지 — AmmoHud가
    /// 폴링해서 잔탄 아이콘 옆에 연기 이펙트를 보여준다.</summary>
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

    /// <summary>매 프레임 SkillCaster.Tick을 불러준다 — SkillCaster는 Node가 아니라
    /// 스스로 _Process를 못 받으므로, "산탄 난사"처럼 시간 경과로 자동 발사되는
    /// 스킬을 위해 이 Node가 대신 넘겨준다.</summary>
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

    /// <summary>좌클릭 — 기본 공격(단일 노트). 누르는 즉시 가장 가까운 눈금(8개
    /// 전부 대상)에서 판정하고, 등급과 무관하게 바로 발동한다.
    ///
    /// 재장전 중이거나 산탄 난사가 활성 상태면 판정/콤보 기록 없이 무시한다 —
    /// 재장전 중 공격 불가, 난사 중엔 자동 연사와 겹쳐 탄이 새는 걸 막기 위해
    /// 수동 공격을 막는다.</summary>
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

    /// <summary>우클릭 누름 — 차지 시작. 발동은 놓는 순간(OnChargeAttackReleased)에
    /// 실제 경과 시간을 보고 가른다. 시작 눈금은 롱노트 채우기의 시작점으로 쓰기
    /// 위해 여기서 한 번 판정/기록만 해둔다.
    ///
    /// OnBasicAttackPressed와 같은 이유로 재장전 중/난사 활성 중엔 아예 시작하지
    /// 않는다 — 시작을 허용하면 그 사이 상태가 바뀌어도 놓는 순간 판정이 새어
    /// 나갈 수 있어서다.</summary>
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

    /// <summary>차지를 놓는(또는 마디 자동 초기화로 강제 종료되는) 시점에 딱 한 번
    /// 불러 발동 여부를 가른다 — 눈금 경계가 아니라 실제 경과 시간(초)이 기준.
    /// MinHoldRatio 미만이면 미완성으로 무산(판단은 반드시 IsPastMinHoldThreshold의
    /// 실제 경과 시간만 기준 — 다음 눈금을 채웠는지로 판단하면 시작/종료가 같은
    /// 눈금에 몰릴 때 오판이 생긴다). 완성됐으면 시작 눈금 다음부터 놓은 눈금까지
    /// Hold로 채워 롱노트로 확정(다른 입력이 있는 눈금을 만나면 중단). 등급과
    /// 무관하게 항상 발동 — Miss여도 발사되고 데미지 배율만 줄어든다.</summary>
    private void EndChargeIfInProgress(double releaseLabel)
    {
        if (_heldWeaponId is null)
            return;

        if (!IsPastMinHoldThreshold)
        {
            // 너무 짧게 눌렀다 뗌 — 차지 미완성, 발동하지 않는다. OnChargeAttackPressed가
            // 임시로 넣어둔 Single 기록(나중에 Hold로 승격될 자리표시자)을 지워서,
            // 미완성 차지가 콤보 판정에 "좌클릭 단일 노트"처럼 남지 않게 한다
            // (_slotClaimed는 유지 — 이번 마디 이 눈금은 이미 소모됨).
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

        // 판정과 무관하게 항상 발사 — 데미지는 grade와 실제로 누르고 있던
        // 시간(heldSeconds)을 따라간다.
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

        // 콤보는 장착 무기 하나로 WeaponSheetMusicLibrary를 조회해 매칭한다.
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
