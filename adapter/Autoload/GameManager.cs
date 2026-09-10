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

    /// <summary>로비 제단에서 장착한 무기 ID — 슬롯 하나뿐인 단일 장비. 좌클릭(기본
    /// 공격)/우클릭(차지 공격)은 이 무기 하나가 갖는 두 가지 공격 방식이다.</summary>
    public string? EquippedWeaponId { get; private set; }

    public IReadOnlyDictionary<string, WeaponDefinition> Weapons => _weapons;
    private readonly Dictionary<string, WeaponDefinition> _weapons = new();

    [Signal]
    public delegate void StateChangedEventHandler(GameFlowState newState);

    [Signal]
    public delegate void EquippedWeaponChangedEventHandler(string weaponId);

    /// <summary>목표는 지금 "일반 몬스터 20마리 처치" 하나뿐 — 달성 즉시 NoticeCenter로
    /// 알리고, BossPromptDelaySeconds 뒤 BossAltarObjectiveReady를 발신해 우상단 목표
    /// 문구(BattleObjectiveHud)를 다음 목표로 바꾼다. 보스 소환 자체는 검은색 제단
    /// (BlackAltar)의 별도 TODO.</summary>
    public const int NormalMonsterKillTarget = 20;
    public const double BossPromptDelaySeconds = 2.5;

    public int NormalMonsterKillCount { get; private set; }
    public bool NormalMonsterObjectiveDone { get; private set; }

    /// <summary>사망 화면의 "처치한 유닛" 표시용 — NormalMonsterKillCount(목표 판정용,
    /// 20에서 상한)와 달리 몬스터 종류/목표 달성 여부 무관하게 상한 없이 전부 센다.</summary>
    public int TotalKillCount { get; private set; }

    /// <summary>배틀 시작(ResetBattleObjective)부터 흐른 시간(초) — 사망 화면 "버틴 시간"
    /// 계산 기준. _Process(delta)로 직접 누적한다 — GameManager는 기본 ProcessMode
    /// (Pausable)라 일시정지 중엔 _Process가 안 불려 누적이 자동으로 멈춘다.</summary>
    public double BattleElapsedSeconds { get; private set; }

    /// <summary>보스 제단(BlackAltar) 상호작용 가능 여부 — BossAltarObjectiveReady 발신과
    /// 동시에 true가 되어, 화면 문구(BattleObjectiveHud)와 상호작용 가능 여부(BlackAltar)가
    /// 항상 같이 바뀐다.</summary>
    public bool BossAltarReady { get; private set; }

    [Signal]
    public delegate void BossAltarObjectiveReadyEventHandler();

    /// <summary>배틀맵 진입 시점부터 흐르는 재앙의 군단 소환 카운트다운(초). 실제 시간
    /// 계산은 여기 _Process 누적이 단일 소스 — BattleObjectiveHud는 LegionRemainingSeconds를
    /// 읽어 표시만 하고, EnemySpawner(재앙의 군단 전용)는 LegionTimerElapsed를 구독해
    /// 스폰을 시작하므로 표시와 실제 발동이 어긋나지 않는다. GetTree().CreateTimer는
    /// 기본 processAlways=true라 일시정지·씬 전환에도 안전하지 않아 쓰지 않는다.</summary>
    public const double LegionCountdownSeconds = 60.0;

    /// <summary>재앙의 군단 소환까지 이 시간(초) 이하로 남으면 미리 notice로 한 번
    /// 알린다 — ActivateLegion의 "소환되었습니다" notice와는 별개.</summary>
    public const double LegionWarningThresholdSeconds = 5.0;

    public bool LegionActive { get; private set; }
    private double _legionElapsedSeconds;
    private bool _legionWarningPushed;

    /// <summary>목표 달성 후 BossPromptDelaySeconds가 지나면 BossAltarReady를 true로
    /// 바꾸고 신호를 보낸다 — LegionCountdownSeconds와 같은 이유로 _Process 누적을 쓴다.</summary>
    private bool _bossPromptPending;
    private double _bossPromptElapsedSeconds;

    [Signal]
    public delegate void LegionTimerElapsedEventHandler();

    /// <summary>재앙의 군단 소환까지 남은 시간(초), 0 밑으로 안 내려감. LegionActive가
    /// true가 된 뒤에는 UI가 이 값 대신 LegionActive를 보고 별도 문구를 그린다.</summary>
    public double LegionRemainingSeconds => Mathf.Max(0.0, LegionCountdownSeconds - _legionElapsedSeconds);

    public override void _Process(double delta)
    {
        // 배틀 중이 아니면(로비/타이틀) 아무 것도 누적하지 않는다 — 빼먹으면 타이틀
        // 화면에 오래 머물기만 해도 재앙의 군단 타이머가 흘러버린다.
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

    /// <summary>배틀 시간 누적이 지금 진행 중인지 — ResetBattleObjective(배틀 진입)에서
    /// true, ResetBattleObjectiveState(배틀 종료/타이틀 복귀)에서 false. false인 동안은
    /// _Process가 즉시 리턴해 재앙의 군단/보스 프롬프트/버틴 시간이 흐르지 않는다.</summary>
    private bool BattleTimersActive { get; set; }

    private void ActivateLegion()
    {
        LegionActive = true;
        EmitSignal(SignalName.LegionTimerElapsed);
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

    /// <summary>타이틀 화면 도달 시(TitleScreen._Ready) 호출 — 배틀 상태를 전부 초기값으로
    /// 되돌리고 장착 무기도 기본값으로 되돌린다. 새 카운트다운은 시작하지 않는다.</summary>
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

    /// <summary>제단에서 무기를 장착(교체)한다. 장비는 항상 하나 장착돼 있어야 하므로
    /// "해제" 개념은 없다 — 다른 제단에 가서 장착하면 그냥 바뀐다.</summary>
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

    /// <summary>현재 장착 무기의 실효 BPM(무기마다 다름) — 로비(미리보기)와 전투(실제
    /// 판정)가 같은 규칙을 공유하도록 여기 한 곳에 둔다.</summary>
    public double ComputeEffectiveBpm(double fallbackBpm) =>
        TryGetWeapon(EquippedWeaponId, out var weapon) ? weapon.Bpm : fallbackBpm;

    public void TransitionTo(GameFlowState state)
    {
        CurrentState = state;
        EmitSignal(SignalName.StateChanged, (int)state);
    }
}
