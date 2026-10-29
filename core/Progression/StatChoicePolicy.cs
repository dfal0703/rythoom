using System;
using System.Collections.Generic;

namespace Rythoom.Core.Progression;

/// <summary>스탯 제단이 보여줄 선택지 — 스탯 종류 전체에서 겹치지 않게 ChoiceCount개를 무작위로 뽑고, 카드마다
/// 희귀도를 확률(RarityInfo.StatWeight)대로 따로 정한다. Godot에 의존하지 않는다.</summary>
public static class StatChoicePolicy
{
    public const int ChoiceCount = 3;

    public static IReadOnlyList<LevelUpChoice> Generate(Random random)
    {
        var stats = new List<StatKind>(Enum.GetValues<StatKind>());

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
}
