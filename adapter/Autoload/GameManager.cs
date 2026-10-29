using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Resources;
using Rythoom.Core;
using Rythoom.Core.Combat;
using Rythoom.Core.Items;
using Rythoom.Core.Progression;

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

    /// <summary>이번 판의 성장 상태(레벨/경험치/해금한 악보/스킬 강화) — 배틀 진입
    /// (ResetBattleObjective)과 타이틀 복귀(ResetAll) 때 초기화된다.</summary>
    public RunProgression Progression { get; } = new();

    /// <summary>이번 판에서 스킬마다 쌓인 강화 횟수 — 스킬은 이 값을 읽어 자기 효과를 바꾼다.</summary>
    public SkillEnhancements SkillEnhancements => Progression.Enhancements;

    /// <summary>경험치/레벨이 바뀔 때마다 — 경험치 바가 다시 그린다.</summary>
    [Signal]
    public delegate void ExperienceChangedEventHandler();

    /// <summary>선택 화면이 열려야 할 때(레벨업 또는 스탯 제단) — CurrentChoiceSource/
    /// CurrentLevelUpLevel/CurrentLevelUpChoices를 읽어 선택 화면을 띄운다. 선택하면
    /// ChooseLevelUp으로 돌려준다.</summary>
    [Signal]
    public delegate void LevelUpChoiceRequestedEventHandler();

    /// <summary>쓸 수 있는 악보(GetActiveSheetMusic 결과)가 바뀌었을 때 — 악보 패널이 다시
    /// 그린다.</summary>
    [Signal]
    public delegate void SheetMusicChangedEventHandler();

    /// <summary>스탯 제단 스탯(Progression.Stats)이 바뀌었을 때(선택·초기화) — 최대 체력처럼 값을
    /// 들고 있는 소비처가 다시 계산한다. 이동 속도·방어력·경험치는 쓸 때마다 읽으므로 구독이
    /// 필요 없다.</summary>
    [Signal]
    public delegate void StatsChangedEventHandler();

    /// <summary>가진 아이템(Progression.Items)이 바뀌었을 때(획득·초기화) — 아이템 바가 다시 그리고,
    /// 보호막처럼 상태를 들고 있는 소비처(PlayerHealth)가 다시 맞춘다. 독·흡혈·밀치기·처형·가시는
    /// 쓸 때마다 단계를 읽으므로 구독이 필요 없다.</summary>
    [Signal]
    public delegate void ItemsChangedEventHandler();

    /// <summary>지금 화면에 떠 있는 선택지 — 비어있으면 선택 중이 아니다.</summary>
    public IReadOnlyList<LevelUpChoice> CurrentLevelUpChoices { get; private set; } = System.Array.Empty<LevelUpChoice>();

    /// <summary>CurrentLevelUpChoices가 열린 레벨(스탯 제단이면 0).</summary>
    public int CurrentLevelUpLevel { get; private set; }

    /// <summary>CurrentLevelUpChoices가 열린 계기.</summary>
    public ChoiceSource CurrentChoiceSource { get; private set; }

    /// <summary>선택지를 열지 못하고 줄 서 있는 선택들 — 경험치가 한 번에 여러 레벨을 올렸거나
    /// 선택 중에 또 레벨이 오르거나 제단이 활성화된 경우, 앞 선택이 끝나야 다음 것이 열린다.</summary>
    private readonly Queue<PendingChoice> _pendingChoices = new();
    private readonly System.Random _levelUpRandom = new();

    [Signal]
    public delegate void StateChangedEventHandler(GameFlowState newState);

    [Signal]
    public delegate void EquippedWeaponChangedEventHandler(string weaponId);

    /// <summary>목표는 지금 "일반 몬스터 100마리 처치" 하나뿐 — 달성 즉시 NoticeCenter로
    /// 알리고, BossPromptDelaySeconds 뒤 BossAltarObjectiveReady를 발신해 우상단 목표
    /// 문구(BattleObjectiveHud)를 다음 목표로 바꾼다. 보스 소환 자체는 검은색 제단
    /// (BlackAltar)의 별도 TODO.</summary>
    public const int NormalMonsterKillTarget = 100;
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
    public const double LegionCountdownSeconds = 300.0;

    /// <summary>재앙의 군단 소환까지 이 시간(초) 이하로 남으면 미리 notice로 한 번
    /// 알린다 — ActivateLegion의 "소환되었습니다" notice와는 별개.</summary>
    public const double LegionWarningThresholdSeconds = 5.0;

    public bool LegionActive { get; private set; }
    private double _legionElapsedSeconds;
    private bool _legionWarningPushed;

    /// <summary>재앙의 군단이 소환된 뒤 흐른 시간(초) — 이 값으로 군단 강화 단계가 정해진다.</summary>
    private double _legionActiveSeconds;

    /// <summary>시간 정지(아이템)가 끝날 때까지 남은 시간(초) — 0이면 멈춘 게 아니다. 몬스터(Enemy)가 매 틱 읽어
    /// 굳고, 배틀 시간과 같이 _Process delta로 줄어들어 일시정지 중에는 멈춘다.</summary>
    public double TimeStopRemaining { get; private set; }

    /// <summary>이번 시간 정지가 처음에 몇 초였는지 — 남은 비율을 그리는 화면(TimeStopOverlay)이 쓴다.</summary>
    public double TimeStopTotal { get; private set; }

    public bool IsTimeStopped => TimeStopRemaining > 0.0;

    /// <summary>산탄총이 지금 재장전 중인지 — SkillCaster.Tick이 매 프레임 알려주고, 플레이어 이동(재장전 중
    /// 이동 속도 아이템)이 읽는다. 새 판이 시작되면 꺼진다.</summary>
    public bool WeaponReloading { get; set; }

    /// <summary>재앙의 군단의 현재 강화 단계(LegionScaling) — 새로 나오는 군단 몬스터가 이 단계로 만들어진다.</summary>
    public int LegionStrengthStep { get; private set; }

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
        if (TimeStopRemaining > 0.0)
            TimeStopRemaining = Mathf.Max(0.0, TimeStopRemaining - delta);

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
        else
        {
            _legionActiveSeconds += delta;
            int step = LegionScaling.StepOf(_legionActiveSeconds);
            if (step > LegionStrengthStep)
            {
                LegionStrengthStep = step;
                GetNode<NoticeCenter>("/root/NoticeCenter").Push($"재앙의 군단이 더 강해졌습니다. (강화 {step})", NoticeCenter.WarningColor);
            }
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
        _legionActiveSeconds = 0.0;
        LegionStrengthStep = 0;
        TimeStopRemaining = 0.0;
        TimeStopTotal = 0.0;
        WeaponReloading = false;
        _bossPromptPending = false;
        _bossPromptElapsedSeconds = 0.0;
        TotalKillCount = 0;
        BattleElapsedSeconds = 0.0;
        BattleTimersActive = false;
        Progression.Reset();
        _pendingChoices.Clear();
        CurrentLevelUpChoices = System.Array.Empty<LevelUpChoice>();
        CurrentLevelUpLevel = 0;
        CurrentChoiceSource = ChoiceSource.LevelUp;
    }

    /// <summary>배틀맵 진입 시(CombatSession) 호출 — 이전 판의 처치 수/타이머가 새
    /// 판으로 새지 않도록 초기화하고, 재앙의 군단 카운트다운을 새로 시작한다.</summary>
    public void ResetBattleObjective()
    {
        ResetBattleObjectiveState();
        BattleTimersActive = true;
        EmitSignal(SignalName.ExperienceChanged);
        EmitSignal(SignalName.SheetMusicChanged);
        EmitSignal(SignalName.StatsChanged);
        EmitSignal(SignalName.ItemsChanged);
    }

    /// <summary>시간을 seconds초 멈춘다(아이템 "시간 정지") — 이미 멈춰 있으면 더 긴 쪽으로 이어진다.</summary>
    public void StartTimeStop(double seconds)
    {
        if (!BattleTimersActive || seconds <= 0.0)
            return;

        TimeStopRemaining = Mathf.Max(TimeStopRemaining, seconds);
        TimeStopTotal = TimeStopRemaining;
        GetNode<NoticeCenter>("/root/NoticeCenter").Push("시간 정지!", NoticeCenter.QuestCompleteColor);
    }

    /// <summary>부서진 상자(TreasureChest)가 아이템을 내놓는다 — 받을지 말지 고르는 선택을 줄 세운다(다른
    /// 선택이 열려 있으면 그게 끝난 뒤에 열린다). 어느 아이템이 나올지는 선택이 열릴 때 뽑는다.
    /// 더 얻을 아이템이 없으면(전부 최대 단계) 아무 것도 세우지 않고 false를 반환한다.</summary>
    public bool RequestItemChoice()
    {
        if (!BattleTimersActive || !Progression.Items.CanRoll(IsItemAvailable))
            return false;

        _pendingChoices.Enqueue(new PendingChoice(ChoiceSource.Chest, 0));
        OpenNextChoice();
        return true;
    }

    /// <summary>전투 중에 쓸 수 있는 악보 프리셋 — 전투에서는 해금한 악보만 제 슬롯 위치에 남고
    /// 나머지 슬롯은 비어있다. 전투가 아닐 때(로비 등)는 무기의 악보가 전부 열려 있다.
    /// 악보를 읽는 곳은 WeaponSheetMusicLibrary.Find 대신 이 메서드를 쓴다.</summary>
    public WeaponSheetMusicPreset? GetActiveSheetMusic(string? weaponId)
    {
        var full = WeaponSheetMusicLibrary.Find(weaponId);
        if (full is null || CurrentState is not (GameFlowState.Combat or GameFlowState.WaveClear))
            return full;
        return Progression.FilterUnlocked(full);
    }

    /// <summary>경험치를 얻는다(ExperienceOrb 획득). 전투 중이 아니면 무시한다. 스탯 제단의
    /// 경험치 획득량 배율이 곱해진다. 레벨이 오르면 선택 레벨은 선택지를 열고, 선택지가 없는
    /// 레벨은 알림만 띄운다.</summary>
    public void AddExperience(double amount)
    {
        if (!BattleTimersActive)
            return;

        var reachedLevels = Progression.AddExperience(amount * Progression.Stats.ExperienceMultiplier);
        EmitSignal(SignalName.ExperienceChanged);
        foreach (int level in reachedLevels)
            _pendingChoices.Enqueue(new PendingChoice(ChoiceSource.LevelUp, level));
        OpenNextChoice();
    }

    /// <summary>스탯 제단이 활성화됐을 때(StatAltar) 스탯 선택지를 요청한다 — 다른 선택이 열려
    /// 있으면 그게 끝난 뒤에 열린다. 전투 중이 아니면 무시한다.</summary>
    public void RequestStatChoice()
    {
        if (!BattleTimersActive)
            return;

        _pendingChoices.Enqueue(new PendingChoice(ChoiceSource.StatAltar, 0));
        OpenNextChoice();
    }

    /// <summary>대기 중인 선택 중 선택지가 있는 첫 번째를 열어 LevelUpChoiceRequested를 발신한다.
    /// 이미 선택 중이면 아무 것도 안 한다. 선택지가 없는 레벨업은 알림만 띄우고 넘어간다.</summary>
    private void OpenNextChoice()
    {
        if (CurrentLevelUpChoices.Count > 0)
            return;

        var notices = GetNode<NoticeCenter>("/root/NoticeCenter");
        while (_pendingChoices.Count > 0)
        {
            var pending = _pendingChoices.Dequeue();
            var choices = GenerateChoices(pending);
            if (choices.Count == 0)
            {
                notices.Push(
                    pending.Source == ChoiceSource.Chest ? "더 얻을 수 있는 아이템이 없습니다." : $"레벨 {pending.Level}",
                    NoticeCenter.InfoColor);
                continue;
            }

            CurrentChoiceSource = pending.Source;
            CurrentLevelUpLevel = pending.Level;
            CurrentLevelUpChoices = choices;
            EmitSignal(SignalName.LevelUpChoiceRequested);
            return;
        }
    }

    /// <summary>지금 장착한 무기로 상자에서 나올 수 있는 아이템인지(다른 무기 전용 아이템은 제외).</summary>
    private bool IsItemAvailable(ItemKind item) => ItemEffects.IsAvailableFor(item, EquippedWeaponId);

    /// <summary>열리는 순간의 상태로 선택지를 만든다 — 상자는 줄 서 있는 사이 다른 상자로 아이템이 전부
    /// 최대 단계가 됐을 수 있어 비어서 돌아올 수 있다(받을 아이템과 "받지 않음" 한 쌍).</summary>
    private IReadOnlyList<LevelUpChoice> GenerateChoices(PendingChoice pending)
    {
        switch (pending.Source)
        {
            case ChoiceSource.StatAltar:
                return StatChoicePolicy.Generate(_levelUpRandom);
            case ChoiceSource.Chest:
                return Progression.Items.Roll(_levelUpRandom, IsItemAvailable) is { } item
                    ? new[] { LevelUpChoice.Take(item), LevelUpChoice.Decline(item) }
                    : System.Array.Empty<LevelUpChoice>();
            default:
                return LevelUpChoicePolicy.Generate(
                    pending.Level,
                    WeaponSheetMusicLibrary.Find(EquippedWeaponId),
                    Progression.UnlockedSkills,
                    Progression.Enhancements,
                    _levelUpRandom);
        }
    }

    /// <summary>열려 있는 선택지 중 index번째를 고른다. 적용한 뒤 대기 중인 다음 선택이 있으면
    /// 이어서 연다(LevelUpChoiceRequested가 다시 발신된다).</summary>
    public void ChooseLevelUp(int index)
    {
        if (index < 0 || index >= CurrentLevelUpChoices.Count)
            return;

        var choice = CurrentLevelUpChoices[index];
        CurrentLevelUpChoices = System.Array.Empty<LevelUpChoice>();
        Progression.Apply(choice);

        var notices = GetNode<NoticeCenter>("/root/NoticeCenter");
        switch (choice.Kind)
        {
            case LevelUpChoiceKind.UnlockSheet:
                EmitSignal(SignalName.SheetMusicChanged);
                notices.Push($"악보 해금 : {SkillDescriptions.NameOf(choice.SkillId)}", NoticeCenter.QuestCompleteColor);
                break;
            case LevelUpChoiceKind.EnhanceSkill:
                notices.Push($"스킬 강화 : {SkillDescriptions.NameOf(choice.SkillId)} Lv.{Progression.Enhancements.LevelOf(choice.SkillId)}", NoticeCenter.QuestCompleteColor);
                break;
            case LevelUpChoiceKind.StatBoost:
                EmitSignal(SignalName.StatsChanged);
                notices.Push($"스탯 증가 : [{RarityInfo.NameOf(choice.Rarity)}] {StatDescriptions.IncreaseText(choice.Stat, choice.Rarity)}", NoticeCenter.QuestCompleteColor);
                break;
            case LevelUpChoiceKind.BoostDamage:
                notices.Push($"피해 증가 : {SkillDescriptions.NameOf(choice.SkillId)} +{Progression.Enhancements.DamageBoostLevelOf(choice.SkillId) * SkillEnhancements.DamageBoostPerLevel * 100:0}%", NoticeCenter.QuestCompleteColor);
                break;
            case LevelUpChoiceKind.TakeItem:
                EmitSignal(SignalName.ItemsChanged);
                notices.Push($"아이템 획득 : [{RarityInfo.NameOf(ItemEffects.RarityOf(choice.Item))}] {ItemDescriptions.NameOf(choice.Item)} Lv.{Progression.Items.LevelOf(choice.Item)}", NoticeCenter.QuestCompleteColor);
                notices.Push(ItemDescriptions.SummaryOf(choice.Item), NoticeCenter.InfoColor);
                break;
        }

        OpenNextChoice();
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
