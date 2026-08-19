using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Resources;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Autoload;

public enum GameFlowState
{
    Title,
    Lobby,
    Combat,
    WaveClear,
}

/// <summary>
/// 전역 게임 흐름 상태 보관용 Autoload. 실제 상태 "전이" 규칙은 Godot State Charts
/// 애드온(addons/godot_state_charts)으로 별도 구성 예정 — 이 클래스는 현재 상태,
/// 무기 데이터(.tres) 로딩 같은 세션 데이터를 들고 있는 저장소 역할.
///
/// (2026-08-18 리팩토링: 원소 데이터 로딩/조회는 예전 "왼손/오른손 원소 콤보"
/// 시절 인프라였는데, 무기 시스템 도입 이후 그 콤보 발동 경로(fire_tornado 등)가
/// 어떤 악보에서도 참조되지 않는 죽은 코드였음이 확인돼 전부 제거함 — Elements/
/// TryGetElement/LoadElements, resources/elements/*.tres, ElementResource.cs,
/// ElementDefinition.cs 전부 포함.)
/// </summary>
public partial class GameManager : Node
{
    private static readonly string[] WeaponResourcePaths =
    {
        "res://resources/weapons/shotgun.tres",
        "res://resources/weapons/laser.tres",
        "res://resources/weapons/sniper.tres",
        "res://resources/weapons/melee.tres",
    };

    public GameFlowState CurrentState { get; private set; } = GameFlowState.Title;

    /// <summary>로비 제단에서 장착한 무기 ID. 예전엔 왼손/오른손에 각각 원소를 드는
    /// "양손" 개념이었지만, 이제 "하나의 장비" 개념이라 슬롯이 하나뿐이다(제단도
    /// 2개가 아니라 무기 종류별로 4개, 2026-08-14 사용자 요청). 좌클릭(기본 공격)과
    /// 우클릭(차지 공격)은 서로 다른 무기가 아니라 이 하나의 무기가 갖는 두 가지
    /// 공격 방식일 뿐이다.</summary>
    public string? EquippedWeaponId { get; private set; }

    public IReadOnlyDictionary<string, WeaponDefinition> Weapons => _weapons;
    private readonly Dictionary<string, WeaponDefinition> _weapons = new();

    [Signal]
    public delegate void StateChangedEventHandler(GameFlowState newState);

    [Signal]
    public delegate void EquippedWeaponChangedEventHandler(string weaponId);

    /// <summary>2026-08-18 사용자 요청 — "체력과 게임 목표 만들거야" 중 목표 파트.
    /// 지금은 목표가 "일반 몬스터 20마리 처치" 하나뿐이라 카운터 하나로 충분하다.
    /// 보스 몬스터가 아직 정해지지 않아(사용자 요청으로 범위 제외) 그다음 단계는
    /// "검은색 제단에서 F키로 소환"이라는 안내 문구로만 존재하고 실제 소환 로직은
    /// BlackAltar 쪽 TODO로 남아 있다.
    ///
    /// 목표 달성 "순간"과 "다음 목표 문구로 바뀌는 순간"을 분리했다 — 사용자가
    /// "화면 중앙에 크게 뜨고 [나서] 목표를 바꿔줘"라고 했으므로, 목표가 달성되는
    /// 즉시 NoticeCenter로 알림을 띄우면서(2026-08-18 재수정: "notice라는 개념 사용할거야
    /// ... 모든 퀘스트들도 완료 시 띄워주고" — 전용 화면 중앙 배너였던 AchievementBanner를
    /// 걷어내고 이 알림으로 대체) 우상단 목표 문구(BattleObjectiveHud)는 그대로 두다가,
    /// BossPromptDelaySeconds 뒤에 발신되는 BossAltarObjectiveReady를 받고서야 문구를
    /// 바꾼다 — 알림을 읽을 시간을 준 뒤에 다음 목표로 넘어가는 느낌을 주기 위해서다.</summary>
    public const int NormalMonsterKillTarget = 20;
    public const double BossPromptDelaySeconds = 2.5;

    public int NormalMonsterKillCount { get; private set; }
    public bool NormalMonsterObjectiveDone { get; private set; }

    /// <summary>2026-08-18 사용자 요청: "사망시 결과 화면에 처치한 유닛과 버틴
    /// 시간 표시해줘" — NormalMonsterKillCount는 목표(20마리) 달성 여부 판정용이라
    /// 20에서 멈추고, 재앙의 군단은 아예 안 센다. 사망 화면에는 그 배틀에서 실제로
    /// 처치한 몬스터 수 전부(종류/목표 달성 여부 무관, 상한 없음)를 보여줘야 하므로
    /// 별도로 센다 — Enemy.Die()가 몬스터 종류와 무관하게 항상 호출.</summary>
    public int TotalKillCount { get; private set; }

    /// <summary>배틀 시작(ResetBattleObjective)부터 흐른 시간(초) — 사망 화면의
    /// "버틴 시간"을 계산하는 기준. 2026-08-18 재수정: "일시정지 중에 버프 지속시간이
    /// 흐르는거 같은데, 일시정지는 모든 시간의 흐름이 멈추어야 해" — 예전엔
    /// Time.GetTicksMsec()(실제 벽시계, 일시정지와 무관하게 항상 흐름) 기준
    /// 시작 시각을 찍어두고 "지금 - 시작"으로 계산했는데, 이러면 일시정지 메뉴를
    /// 오래 띄워놔도 그 시간만큼 그대로 흘러버린다. _Process(delta)에서 직접
    /// 누적하는 방식으로 바꿨다 — GameManager는 별도 ProcessMode 지정이 없어
    /// 기본값(Pausable)이라, 일시정지 중엔 _Process 자체가 안 불려서 누적이
    /// 저절로 멈춘다(추가 분기 코드 없이 "안 불림 = 안 흐름"이 자동으로 보장됨).</summary>
    public double BattleElapsedSeconds { get; private set; }

    /// <summary>2026-08-18 사용자 요청("상호작용 키" 관련) — "보스 제단 상호작용
    /// 목표가 생기기 전까지는 상호작용이 불가능해. 해당 목표가 생기면 활성화됨
    /// 으로 바뀌어." BossAltarObjectiveReady가 발신되는 순간과 정확히 같이 true가
    /// 되므로, BlackAltar.CanInteract가 이 값을 그대로 읽으면 화면 문구
    /// (BattleObjectiveHud)·상호작용 가능 여부(BlackAltar)가 항상 같은 순간에
    /// 같이 바뀐다.</summary>
    public bool BossAltarReady { get; private set; }

    [Signal]
    public delegate void BossAltarObjectiveReadyEventHandler();

    /// <summary>2026-08-18 사용자 요청: "재앙의 군단 소환까지 - 03:00 에서 타이머가
    /// 줄어드는거지. 타이머가 끝나면 ... 재앙의 군단 몬스터가 스폰돼." — 배틀맵
    /// 진입 시점부터 흐르는 별도 카운트다운. 실제 시간 재기는 여기(단일 소스)에서
    /// _Process 누적으로 하고, BattleObjectiveHud는 LegionRemainingSeconds를 매
    /// 프레임 읽어 표시만 하며, EnemySpawner(재앙의 군단 전용 노드)는
    /// LegionTimerElapsed를 구독해 스폰을 시작한다 — 표시와 실제 발동 타이밍이
    /// 어긋날 일이 없다.
    ///
    /// 재수정(2026-08-18, "일시정지 중에 버프 지속시간이 흐르는거 같은데, 일시정지는
    /// 모든 시간의 흐름이 멈추어야 해" — 리팩토링 지시 중 하나): 예전엔
    /// GetTree().CreateTimer(...)로 한 번 예약해두는 방식이었는데, Godot의
    /// SceneTreeTimer는 기본값이 processAlways=true라 일시정지와 무관하게 실제
    /// 시간이 흐르는 대로 카운트다운되는 게 기본 동작이다 — 즉 일시정지 메뉴를
    /// 오래 띄워놔도 재앙의 군단 소환 타이머는 그동안 계속 줄어들고 있었다. 게다가
    /// CreateTimer 콜백은 씬이 바뀌어도 취소되지 않는 문제까지 있어서(GameManager는
    /// Autoload라 죽지 않음) 한때 별도의 세션 토큰(_battleSessionToken)으로 낡은
    /// 콜백을 걸러내야 했다. 지금은 _Process(delta)에서 직접 누적하는 방식으로
    /// 바꿔서 두 문제를 한 번에 없앴다 — GameManager가 Pausable(기본값, 별도 지정
    /// 없음)이라 일시정지 중엔 _Process 자체가 안 불려 누적이 저절로 멈추고, 예약된
    /// "미래의 콜백"이라는 게 아예 없어져서(매 프레임 직접 조건을 검사) 세션 토큰
    /// 같은 별도 무효화 장치도 더 이상 필요 없다.
    /// </summary>
    // 2026-08-18 재수정: "재앙의 군단 스폰시간 60초로 늘리고" — 테스트값(10초)에서
    // 60초로 조정.
    public const double LegionCountdownSeconds = 60.0;

    /// <summary>재앙의 군단 소환까지 이 시간(초) 이하로 남으면 미리 notice로 한 번
    /// 알린다(2026-08-18 사용자 요청: "재앙의 군단 시간 5초 남으면, 잠시후 재앙의
    /// 군단이 소환됩니다. 라고 notice 띄워줘") — ActivateLegion의 "소환되었습니다"
    /// notice와는 별개로, 그 직전에 미리 대비할 시간을 준다.</summary>
    public const double LegionWarningThresholdSeconds = 5.0;

    public bool LegionActive { get; private set; }
    private double _legionElapsedSeconds;
    private bool _legionWarningPushed;

    /// <summary>목표 달성 순간부터 BossPromptDelaySeconds가 지나면 BossAltarReady를
    /// true로 바꾸고 신호를 보낸다 — 위 재앙의 군단 타이머와 같은 이유로 CreateTimer
    /// 대신 _Process 누적을 쓴다.</summary>
    private bool _bossPromptPending;
    private double _bossPromptElapsedSeconds;

    [Signal]
    public delegate void LegionTimerElapsedEventHandler();

    /// <summary>지금 시점 기준 재앙의 군단 소환까지 남은 시간(초) — 0 밑으로는 안
    /// 내려간다. LegionActive가 true가 된 뒤에는 UI가 이 값 대신 LegionActive를 보고
    /// 별도 문구를 그린다(BattleObjectiveHud 참고).</summary>
    public double LegionRemainingSeconds => Mathf.Max(0.0, LegionCountdownSeconds - _legionElapsedSeconds);

    public override void _Process(double delta)
    {
        // 배틀 중이 아니면(로비/타이틀) 아무 것도 누적하지 않는다 — 예전엔
        // GetTree().CreateTimer(...)가 ResetBattleObjective()에서 딱 한 번만
        // 예약되는 구조라 배틀 밖에서는 애초에 타이머 자체가 존재하지 않았는데,
        // 여기서 그 조건을 빼먹으면 타이틀 화면에 오래 머물기만 해도 재앙의 군단
        // 타이머가 흘러버린다.
        if (!BattleTimersActive)
            return;

        BattleElapsedSeconds += delta;

        if (!LegionActive)
        {
            _legionElapsedSeconds += delta;

            if (!_legionWarningPushed && LegionRemainingSeconds <= LegionWarningThresholdSeconds)
            {
                _legionWarningPushed = true;
                GetNode<NoticeCenter>("/root/NoticeCenter").Push("잠시후 재앙의 군단이 소환됩니다.", NoticeCenter.WarningColor);
            }

            if (_legionElapsedSeconds >= LegionCountdownSeconds)
                ActivateLegion();
        }

        if (_bossPromptPending)
        {
            _bossPromptElapsedSeconds += delta;
            if (_bossPromptElapsedSeconds >= BossPromptDelaySeconds)
            {
                _bossPromptPending = false;
                BossAltarReady = true;
                EmitSignal(SignalName.BossAltarObjectiveReady);
            }
        }
    }

    /// <summary>배틀 관련 시간 누적이 지금 진행 중인지 — ResetBattleObjective()(배틀맵
    /// 진입)에서 true, ResetBattleObjectiveState()(배틀 종료/타이틀 복귀)에서 false로
    /// 돌아간다. 이 값이 false인 동안은 _Process가 즉시 리턴하므로 재앙의 군단/보스
    /// 프롬프트/버틴 시간 전부 로비·타이틀에서는 흐르지 않는다.</summary>
    private bool BattleTimersActive { get; set; }

    private void ActivateLegion()
    {
        LegionActive = true;
        EmitSignal(SignalName.LegionTimerElapsed);

        // 2026-08-18 사용자 요청: "재앙의 군단 소환시 notice를 이용해 플레이어에게
        // 알려주게 해줘".
        GetNode<NoticeCenter>("/root/NoticeCenter").Push("재앙의 군단이 소환되었습니다!", NoticeCenter.WarningColor);
    }

    /// <summary>배틀 관련 값만 초기 상태로 되돌린다(EquippedWeaponId 등 배틀 밖
    /// 값은 안 건드림) — ResetBattleObjective/ResetAll이 공유하는 부분만 뺐다.</summary>
    private void ResetBattleObjectiveState()
    {
        NormalMonsterKillCount = 0;
        NormalMonsterObjectiveDone = false;
        BossAltarReady = false;
        LegionActive = false;
        _legionElapsedSeconds = 0.0;
        _legionWarningPushed = false;
        _bossPromptPending = false;
        _bossPromptElapsedSeconds = 0.0;
        TotalKillCount = 0;
        BattleElapsedSeconds = 0.0;
        BattleTimersActive = false;
    }

    /// <summary>배틀맵 진입 시(CombatSession) 호출 — 이전 판의 처치 수/타이머가 새
    /// 판으로 새지 않도록 초기화하고, 재앙의 군단 카운트다운을 새로 시작한다.</summary>
    public void ResetBattleObjective()
    {
        ResetBattleObjectiveState();
        BattleTimersActive = true;
    }

    /// <summary>타이틀 화면에 도달하면(TitleScreen._Ready, "어떤 이유로든") 호출 —
    /// 배틀 상태를 전부 초기값으로 되돌리고, 장착 무기도 최초 부팅 시 기본값으로
    /// 되돌린다. 새 카운트다운은 시작하지 않는다(타이틀에서는 어떤 배틀도 진행
    /// 중이 아니므로).</summary>
    public void ResetAll()
    {
        ResetBattleObjectiveState();
        SetEquippedWeapon(DefaultWeaponId);
    }

    /// <summary>몬스터가 죽을 때마다(종류 무관) Enemy.Die()가 항상 호출 — 사망
    /// 화면의 "처치한 유닛" 표시용. 상한 없음.</summary>
    public void RegisterKill()
    {
        TotalKillCount++;
    }

    /// <summary>일반 몬스터가 죽을 때마다 Enemy.Die()가 호출. 목표를 이미 달성한
    /// 뒤에는 더 세지 않는다(그 이후엔 문구 자체가 바뀌므로 카운트가 의미 없음).</summary>
    public void RegisterNormalMonsterKill()
    {
        if (NormalMonsterObjectiveDone)
            return;

        NormalMonsterKillCount = Mathf.Min(NormalMonsterKillCount + 1, NormalMonsterKillTarget);
        if (NormalMonsterKillCount < NormalMonsterKillTarget)
            return;

        NormalMonsterObjectiveDone = true;

        // 2026-08-18 사용자 요청: "모든 퀘스트들도 완료 시 띄워주고" — 앞으로 다른
        // 퀘스트가 생겨도 그 완료 지점에서 이렇게 NoticeCenter.Push만 부르면 된다.
        GetNode<NoticeCenter>("/root/NoticeCenter").Push(
            $"목표 완료 : 일반 몬스터 처치 - {NormalMonsterKillCount}/{NormalMonsterKillTarget}",
            NoticeCenter.QuestCompleteColor);

        _bossPromptPending = true;
        _bossPromptElapsedSeconds = 0.0;
    }

    /// <summary>로비 제단에서 아무것도 고르지 않은 채로 테스트할 때를 위한 기본값 —
    /// 제단 앞에서 F(상호작용 키)를 누르면 Altar.Interact()가 이 값을 덮어씀.
    /// ResetAll()도 "최초 부팅 상태로 되돌린다"는 의미로 이 값을 그대로 재사용한다.</summary>
    private const string DefaultWeaponId = "shotgun";

    public override void _Ready()
    {
        LoadWeapons();
        SetEquippedWeapon(DefaultWeaponId);
    }

    private void LoadWeapons()
    {
        foreach (var path in WeaponResourcePaths)
        {
            var resource = GD.Load<WeaponResource>(path);
            if (resource is null)
            {
                GD.PushError($"무기 리소스를 찾을 수 없습니다: {path}");
                continue;
            }
            var def = resource.ToCore();
            _weapons[def.Id] = def;
        }
    }

    /// <summary>제단에서 무기를 장착(교체)한다. 원소 로드아웃과 달리 "해제" 개념이
    /// 없다 — 장비는 항상 하나 장착돼 있어야 하므로, 다른 제단에 가서 장착하면 그냥
    /// 바뀐다.</summary>
    public void SetEquippedWeapon(string weaponId)
    {
        EquippedWeaponId = weaponId;
        EmitSignal(SignalName.EquippedWeaponChanged, weaponId);
    }

    public bool TryGetWeapon(string? weaponId, out WeaponDefinition weapon)
    {
        if (weaponId is not null && _weapons.TryGetValue(weaponId, out var found))
        {
            weapon = found;
            return true;
        }
        weapon = default!;
        return false;
    }

    /// <summary>
    /// 현재 장착 무기의 실효 BPM — 무기마다 리듬 템포가 다르므로(2026-08-14 사용자
    /// 요청) 장착 무기를 그대로 반영한다. 로비(무기 미리보기)와 전투(실제 판정)가
    /// 같은 규칙을 공유하도록 여기 한 곳에 둠. 예전엔 왼손/오른손 원소 평균이었지만
    /// (ConductorCore.AverageBpm) 이제 무기가 하나뿐이라 평균을 낼 대상이 없다.
    /// </summary>
    public double ComputeEffectiveBpm(double fallbackBpm) =>
        TryGetWeapon(EquippedWeaponId, out var weapon) ? weapon.Bpm : fallbackBpm;

    public void TransitionTo(GameFlowState state)
    {
        CurrentState = state;
        EmitSignal(SignalName.StateChanged, (int)state);
    }
}
