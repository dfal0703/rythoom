using System;
using System.Collections.Generic;
using Rythoom.Core.Combat;

namespace Rythoom.Core.Progression;

/// <summary>
/// 어느 레벨에서 선택지가 나오는지, 나온다면 무엇이 후보가 되는지 정하는 규칙. 선택지가 나오는 레벨은
/// FirstSheetLevel(첫 악보를 고르는 레벨)과 ChoiceLevelInterval의 배수 레벨(5, 10, 15…)이다.
/// 아직 해금하지 않은 악보가 있는 동안에는 선택지가 악보 해금뿐이고(보통 2·5·10·15레벨에 하나씩 해금해
/// 네 악보가 다 열린다), 전부 해금한 뒤부터는 해금한 스킬마다 하나씩 후보가 된다 — 강화가 남은 스킬은
/// "스킬 강화", 더 강화할 게 없는 스킬은 "피해 증가"(횟수 제한 없이 쌓인다)다.
/// 후보가 ChoiceCount보다 많으면 무작위로 ChoiceCount개만 뽑는다. Godot에 의존하지 않는다.
/// </summary>
public static class LevelUpChoicePolicy
{
    public const int FirstSheetLevel = 2;
    public const int ChoiceLevelInterval = 5;
    public const int ChoiceCount = 3;

    public static bool IsChoiceLevel(int level) =>
        level == FirstSheetLevel || (level >= ChoiceLevelInterval && level % ChoiceLevelInterval == 0);

    /// <summary>level에서 나올 선택지 — 선택 레벨이 아니거나 후보가 없으면 빈 목록.</summary>
    public static IReadOnlyList<LevelUpChoice> Generate(
        int level,
        WeaponSheetMusicPreset? preset,
        IReadOnlySet<string> unlockedSkills,
        SkillEnhancements enhancements,
        Random random)
    {
        var candidates = new List<LevelUpChoice>();
        if (preset is null || !IsChoiceLevel(level))
            return candidates;

        foreach (var sheet in preset.Slots)
        {
            if (!sheet.IsEmpty && !unlockedSkills.Contains(sheet.SkillId))
                candidates.Add(new LevelUpChoice(LevelUpChoiceKind.UnlockSheet, sheet.SkillId));
        }

        if (candidates.Count == 0)
        {
            foreach (var sheet in preset.Slots)
            {
                int max = SkillEnhancements.MaxLevelOf(sheet.SkillId);
                if (sheet.IsEmpty || max <= 0)
                    continue;

                var kind = enhancements.LevelOf(sheet.SkillId) < max
                    ? LevelUpChoiceKind.EnhanceSkill
                    : LevelUpChoiceKind.BoostDamage;
                candidates.Add(new LevelUpChoice(kind, sheet.SkillId));
            }
        }

        // Fisher-Yates 셔플 후 앞에서 ChoiceCount개.
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }

        if (candidates.Count > ChoiceCount)
            candidates.RemoveRange(ChoiceCount, candidates.Count - ChoiceCount);
        return candidates;
    }
}
