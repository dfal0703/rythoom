using System.Collections.Generic;
using Rythoom.Core.Combat;
using Rythoom.Core.Items;

namespace Rythoom.Core.Progression;

/// <summary>
/// 한 판 동안의 성장 상태 — 레벨/경험치, 해금한 악보, 스킬 강화. 전투에 들어갈 때마다 Reset으로
/// 초기 상태(1레벨, 해금 없음, 강화 없음)로 되돌린다. Godot에 의존하지 않는다.
/// </summary>
public sealed class RunProgression
{
    public const int StartLevel = 1;

    private readonly HashSet<string> _unlockedSkills = new();
    private int _unlockVersion;

    private WeaponSheetMusicPreset? _filterSource;
    private int _filterVersion = -1;
    private WeaponSheetMusicPreset? _filtered;

    public int Level { get; private set; } = StartLevel;

    /// <summary>현재 레벨에서 다음 레벨로 가는 도중 쌓인 경험치.</summary>
    public double Experience { get; private set; }

    public double ExperienceToNext => ExperienceCurve.RequiredToAdvance(Level);

    public IReadOnlySet<string> UnlockedSkills => _unlockedSkills;

    public SkillEnhancements Enhancements { get; } = new();

    /// <summary>스탯 제단에서 올린 기본 스탯.</summary>
    public PlayerStats Stats { get; } = new();

    /// <summary>상자에서 얻은 아이템.</summary>
    public PlayerItems Items { get; } = new();

    /// <summary>경험치를 더하고, 이번에 새로 도달한 레벨 번호들을 오름차순으로 반환한다(레벨이
    /// 안 올랐으면 빈 목록). 한 번에 여러 레벨이 오를 수 있다.</summary>
    public IReadOnlyList<int> AddExperience(double amount)
    {
        var reachedLevels = new List<int>();
        if (amount <= 0.0)
            return reachedLevels;

        Experience += amount;
        while (Experience >= ExperienceToNext)
        {
            Experience -= ExperienceToNext;
            Level++;
            reachedLevels.Add(Level);
        }
        return reachedLevels;
    }

    /// <summary>선택한 레벨업 보상을 적용한다.</summary>
    public void Apply(LevelUpChoice choice)
    {
        switch (choice.Kind)
        {
            case LevelUpChoiceKind.UnlockSheet:
                if (_unlockedSkills.Add(choice.SkillId))
                    _unlockVersion++;
                break;
            case LevelUpChoiceKind.EnhanceSkill:
                Enhancements.Enhance(choice.SkillId);
                break;
            case LevelUpChoiceKind.StatBoost:
                Stats.Add(choice.Stat, choice.Rarity);
                break;
            case LevelUpChoiceKind.TakeItem:
                Items.Add(choice.Item);
                break;
            case LevelUpChoiceKind.DeclineItem:
                Items.RegisterDecline();
                break;
            case LevelUpChoiceKind.BoostDamage:
                Enhancements.BoostDamage(choice.SkillId);
                break;
        }
    }

    /// <summary>full 프리셋에서 해금한 악보만 남긴 사본 — 해금 상태가 바뀌거나 다른 프리셋을
    /// 넘기기 전까지는 같은 인스턴스를 돌려줘서 매 프레임 불러도 새로 할당하지 않는다.</summary>
    public WeaponSheetMusicPreset FilterUnlocked(WeaponSheetMusicPreset full)
    {
        if (_filtered is null || !ReferenceEquals(_filterSource, full) || _filterVersion != _unlockVersion)
        {
            _filtered = full.OnlyUnlocked(_unlockedSkills);
            _filterSource = full;
            _filterVersion = _unlockVersion;
        }
        return _filtered;
    }

    public void Reset()
    {
        Level = StartLevel;
        Experience = 0.0;
        _unlockedSkills.Clear();
        _unlockVersion++;
        Enhancements.Clear();
        Stats.Clear();
        Items.Clear();
    }
}
