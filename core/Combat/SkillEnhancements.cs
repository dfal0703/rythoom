using System.Collections.Generic;

namespace Rythoom.Core.Combat;

/// <summary>
/// 한 판 동안 스킬(SheetMusic.SkillId)마다 쌓인 "스킬 강화" 횟수. 레벨업 선택지에서
/// 스킬 강화를 고를 때마다 Enhance가 불리고, 각 스킬은 LevelOf로 자기 강화 단계를 읽어
/// 효과를 바꾼다(예: 산탄 강화의 중첩 가능 단계 — DamageCalculator.ShotgunBoostMaxTier).
/// 강화를 모두 끝낸 스킬은 선택지가 "피해 증가"로 바뀌고, 고를 때마다 BoostDamage가 불려 그
/// 스킬의 피해 배율(DamageMultiplierOf)이 횟수 제한 없이 쌓인다.
/// Godot에 의존하지 않는다.
/// </summary>
public sealed class SkillEnhancements
{
    /// <summary>"피해 증가" 한 번이 스킬 피해를 늘리는 비율.</summary>
    public const double DamageBoostPerLevel = 0.2;

    /// <summary>스킬별로 강화할 수 있는 최대 횟수 — 강화 효과가 정의된 스킬만 등록한다.
    /// 여기 없는 스킬은 강화 선택지가 나오지 않는다.</summary>
    private static readonly IReadOnlyDictionary<string, int> MaxLevels = new Dictionary<string, int>
    {
        ["shotgun_boost"] = DamageCalculator.ShotgunBoostTierCap - 1,
        ["shotgun_mine"] = 2,
        ["shotgun_spray"] = 2,
        ["shotgun_impact"] = 2,
    };

    private readonly Dictionary<string, int> _levels = new();
    private readonly Dictionary<string, int> _damageBoosts = new();

    /// <summary>이 스킬을 최대 몇 번까지 강화할 수 있는지 — 강화 효과가 없는 스킬은 0.</summary>
    public static int MaxLevelOf(string skillId) => MaxLevels.GetValueOrDefault(skillId);

    /// <summary>이 스킬의 강화 횟수 — 한 번도 강화하지 않았으면 0.</summary>
    public int LevelOf(string skillId) => _levels.GetValueOrDefault(skillId);

    /// <summary>이 스킬을 한 단계 강화하고 새 강화 횟수를 반환한다.</summary>
    public int Enhance(string skillId)
    {
        int level = LevelOf(skillId) + 1;
        _levels[skillId] = level;
        return level;
    }

    /// <summary>이 스킬에 "피해 증가"를 고른 횟수.</summary>
    public int DamageBoostLevelOf(string skillId) => _damageBoosts.GetValueOrDefault(skillId);

    /// <summary>이 스킬의 피해를 한 번 더 늘리고 새 "피해 증가" 횟수를 반환한다.</summary>
    public int BoostDamage(string skillId)
    {
        int level = DamageBoostLevelOf(skillId) + 1;
        _damageBoosts[skillId] = level;
        return level;
    }

    /// <summary>이 스킬의 피해 배율 — "피해 증가"가 없으면 1.</summary>
    public double DamageMultiplierOf(string skillId) => 1.0 + DamageBoostPerLevel * DamageBoostLevelOf(skillId);

    /// <summary>모든 스킬의 강화와 피해 증가를 초기화 — 새 판 시작/타이틀 복귀 시 호출.</summary>
    public void Clear()
    {
        _levels.Clear();
        _damageBoosts.Clear();
    }
}
