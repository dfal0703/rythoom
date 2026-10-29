using System;
using System.Collections.Generic;

namespace Rythoom.Core.Progression;

/// <summary>스탯 제단이 보여줄 선택지 — 지금 올려 볼 만한 스탯들 중에서 겹치지 않게 ChoiceCount개를 무작위로 뽑고, 카드마다
/// 희귀도를 확률(RarityInfo.StatWeight)대로 따로 정한다. 올려도 쓸모가 없는 스탯은 후보에서 뺀다(IsOffered).
/// Godot에 의존하지 않는다.</summary>
public static class StatChoicePolicy
{
    public const int ChoiceCount = 3;

    public static IReadOnlyList<LevelUpChoice> Generate(Random random, PlayerStats owned)
    {
        var stats = new List<StatKind>();
        foreach (var stat in Enum.GetValues<StatKind>())
            if (IsOffered(stat, owned))
                stats.Add(stat);

        // Fisher-Yates 셔플 후 앞에서 ChoiceCount개.
        for (int i = stats.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (stats[i], stats[j]) = (stats[j], stats[i]);
        }

        var choices = new List<LevelUpChoice>(ChoiceCount);
        for (int i = 0; i < ChoiceCount && i < stats.Count; i++)
            choices.Add(LevelUpChoice.ForStat(stats[i], RarityInfo.RollStat(random)));
        return choices;
    }

    /// <summary>이 스탯을 지금 카드로 보여 줄지 — 치명타 피해는 치명타 확률이 있어야 쓸모가 있고, 회피·치명타 확률은
    /// 상한에 닿으면 더 올려도 변화가 없다.</summary>
    public static bool IsOffered(StatKind stat, PlayerStats owned) => stat switch
    {
        StatKind.CritDamage => owned.PointsOf(StatKind.CritChance) > 0.0,
        StatKind.CritChance => owned.CritChance < PlayerStats.MaxCritChance,
        StatKind.Dodge => owned.DodgeChance < PlayerStats.MaxDodgeChance,
        _ => true,
    };
}
