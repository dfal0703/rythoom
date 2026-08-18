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
/// 원소 데이터(.tres) 로딩, 로비에서 고른 원소 2종 같은 세션 데이터를 들고 있는 저장소 역할.
/// </summary>
public partial class GameManager : Node
{
    private static readonly string[] ElementResourcePaths =
    {
        "res://resources/elements/fire.tres",
        "res://resources/elements/holy.tres",
        "res://resources/elements/wind.tres",
        "res://resources/elements/earth.tres",
    };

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

    /// <summary>콤보 스킬(fire_tornado/fire_aura/fire_laser)이 여전히 원소 조합으로
    /// SheetMusicLibrary를 조회해 발동하므로(SkillCaster.TriggerSkill, 코드는 그대로
    /// 유지) 원소 데이터 자체는 계속 로드해둔다 — 다만 로드아웃(왼손/오른손 배정)은
    /// 더 이상 없고, 무기 시스템과는 별개로 콤보 발동은 이번 작업 범위에서 비활성화
    /// 상태다(PlayerCombat.OnMeasureTail 참고).</summary>
    public IReadOnlyDictionary<string, ElementDefinition> Elements => _elements;
    private readonly Dictionary<string, ElementDefinition> _elements = new();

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

    /// <summary>배틀맵 진입 시각(Time.GetTicksMsec()) — 사망 화면의 "버틴 시간"을
    /// 계산하는 기준. 재앙의 군단 카운트다운(_legionCountdownStartMs)과 같은
    /// 패턴으로 ResetBattleObjective에서 실제 시각을 찍고, ResetBattleObjectiveState
    /// 에서 0으로 되돌린다.</summary>
    private double _battleStartMs;

    /// <summary>지금 시점 기준 이 배틀에서 흐른 시간(초) — 사망 순간 DeathScreen이
    /// 한 번 읽어서 "버틴 시간"으로 표시한다.</summary>
    public double BattleElapsedSeconds => (Time.GetTicksMsec() - _battleStartMs) / 1000.0;

    /// <summary>2026-08-18 사용자 요청("상호작용 키" 관련) — "보스 제단 상호작용
    /// 목표가 생기기 전까지는 상호작용이 불가능해. 해당 목표가 생기면 활성화됨
    /// 으로 바뀌어." BossAltarObjectiveReady가 발신되는 순간과 정확히 같이 true가
    /// 되므로, BlackAltar.CanInteract가 이 값을 그대로 읽으면 화면 문구
    /// (BattleObjectiveHud)·상호작용 가능 여부(BlackAltar)가 항상 같은 순간에
    /// 같이 바뀐다.</summary>
    public bool BossAltarReady { get; private set; }

    [Signal]
    public delegate void BossAltarObjectiveReadyEventHandler();

    /// <summary>2026-08-18 사용자 요청: "어떤 이유로든 타이틀 화면으로 돌아가면,
    /// 모든 타이머와 모든 값이 초기화 되어야 해. 지금 타이머가 죽어서 타이틀
    /// 갔다왔음에도 그대로임." — 실제 원인은 GetTree().CreateTimer로 예약해둔
    /// 콜백(재앙의 군단 카운트다운, 보스 제단 딜레이)이 씬이 바뀌어도 절대 취소되지
    /// 않는다는 점이었다. GameManager는 Autoload라 죽지 않으므로, 예전 판에서 예약된
    /// 타이머가 새 판이 시작된 뒤(ResetBattleObjective가 다시 불린 뒤)에도 계속
    /// 살아있다가 엉뚱한 타이밍에 발동해 방금 리셋한 상태를 다시 덮어써버렸다.
    /// ResetBattleObjective/ResetAll을 부를 때마다 이 토큰을 올리고, 예약된 콜백이
    /// 실제로 실행될 때 그 시점의 토큰이 "지금" 토큰과 같은지 확인해서 — 다르면(이미
    /// 지나간 세션에서 예약된 낡은 콜백이면) 조용히 무시한다.</summary>
    private int _battleSessionToken;

    private void OnBossAltarObjectiveReady(int token)
    {
        if (token != _battleSessionToken)
            return;

        BossAltarReady = true;
        EmitSignal(SignalName.BossAltarObjectiveReady);
    }

    /// <summary>2026-08-18 사용자 요청: "재앙의 군단 소환까지 - 03:00 에서 타이머가
    /// 줄어드는거지. 타이머가 끝나면 ... 재앙의 군단 몬스터가 스폰돼." — 배틀맵
    /// 진입 시점부터 흐르는 별도 카운트다운. 실제 시간 재기는 여기(단일 소스)에서
    /// SceneTreeTimer로 한 번만 하고, BattleObjectiveHud는 LegionRemainingSeconds를
    /// 매 프레임 읽어 표시만 하며, EnemySpawner(재앙의 군단 전용 노드)는
    /// LegionTimerElapsed를 구독해 스폰을 시작한다 — 표시와 실제 발동 타이밍이
    /// 어긋날 일이 없다.</summary>
    // 2026-08-18 재수정: "재앙의 군단 스폰시간 60초로 늘리고" — 테스트값(10초)에서
    // 60초로 조정.
    public const double LegionCountdownSeconds = 60.0;

    public bool LegionActive { get; private set; }
    private double _legionCountdownStartMs;

    [Signal]
    public delegate void LegionTimerElapsedEventHandler();

    /// <summary>지금 시점 기준 재앙의 군단 소환까지 남은 시간(초) — 0 밑으로는 안
    /// 내려간다. LegionActive가 true가 된 뒤에는 UI가 이 값 대신 LegionActive를 보고
    /// 별도 문구를 그린다(BattleObjectiveHud 참고).</summary>
    public double LegionRemainingSeconds =>
        Mathf.Max(0.0, LegionCountdownSeconds - (Time.GetTicksMsec() - _legionCountdownStartMs) / 1000.0);

    private void OnLegionCountdownElapsed(int token)
    {
        if (token != _battleSessionToken || LegionActive)
            return;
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
        _legionCountdownStartMs = 0.0;
        TotalKillCount = 0;
        _battleStartMs = 0.0;
    }

    /// <summary>배틀맵 진입 시(CombatSession) 호출 — 이전 판의 처치 수/타이머가 새
    /// 판으로 새지 않도록 초기화하고, 재앙의 군단 카운트다운을 새로 시작한다.</summary>
    public void ResetBattleObjective()
    {
        _battleSessionToken++; // 이전 세션에서 예약된 콜백을 전부 무효화.
        int token = _battleSessionToken;

        ResetBattleObjectiveState();
        _legionCountdownStartMs = Time.GetTicksMsec();
        _battleStartMs = Time.GetTicksMsec();
        GetTree().CreateTimer(LegionCountdownSeconds).Timeout += () => OnLegionCountdownElapsed(token);
    }

    /// <summary>타이틀 화면에 도달하면(TitleScreen._Ready, "어떤 이유로든") 호출 —
    /// 배틀 상태를 전부 초기값으로 되돌리고, 장착 무기도 최초 부팅 시 기본값으로
    /// 되돌린다. 새 카운트다운은 시작하지 않는다(타이틀에서는 어떤 배틀도 진행
    /// 중이 아니므로) — 세션 토큰만 올려서 이전에 예약돼 있던 콜백을 무효화한다.</summary>
    public void ResetAll()
    {
        _battleSessionToken++;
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

        int token = _battleSessionToken;
        GetTree().CreateTimer(BossPromptDelaySeconds).Timeout += () => OnBossAltarObjectiveReady(token);
    }

    /// <summary>로비 제단에서 아무것도 고르지 않은 채로 테스트할 때를 위한 기본값 —
    /// 제단 앞에서 F(상호작용 키)를 누르면 Altar.Interact()가 이 값을 덮어씀.
    /// ResetAll()도 "최초 부팅 상태로 되돌린다"는 의미로 이 값을 그대로 재사용한다.</summary>
    private const string DefaultWeaponId = "shotgun";

    public override void _Ready()
    {
        LoadElements();
        LoadWeapons();
        SetEquippedWeapon(DefaultWeaponId);
    }

    private void LoadElements()
    {
        foreach (var path in ElementResourcePaths)
        {
            var resource = GD.Load<ElementResource>(path);
            if (resource is null)
            {
                GD.PushError($"원소 리소스를 찾을 수 없습니다: {path}");
                continue;
            }
            var def = resource.ToCore();
            _elements[def.Id] = def;
        }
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

    public bool TryGetElement(string? elementId, out ElementDefinition element)
    {
        if (elementId is not null && _elements.TryGetValue(elementId, out var found))
        {
            element = found;
            return true;
        }
        element = default!;
        return false;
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
