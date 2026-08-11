using System.Collections.Generic;

namespace Rythoom.Core.Combat;

/// <summary>
/// 한 마디 동안 실제로 입력된 눈금별 원소(recordedBeats, 정박+엇박 8칸)가 현재
/// 로드아웃 프리셋의 4개 슬롯 중 어느 악보와 정확히 일치하는지 찾는다.
/// Godot을 전혀 참조하지 않는 순수 로직 — Adapter(PlayerCombat)가 매 마디 끝(라벨
/// 3.7)에 호출해서 매치된 SkillId로 실제 효과를 발동시킨다.
/// </summary>
public static class SheetMusicMatcher
{
    public static SheetMusic? Match(SheetMusicPreset? preset, IReadOnlyList<BeatNote?> recordedBeats)
    {
        if (preset is null)
            return null;

        foreach (var sheet in preset.Slots)
        {
            if (sheet.IsEmpty)
                continue;
            if (BeatsEqual(sheet.Beats, recordedBeats))
                return sheet;
        }

        return null;
    }

    private static bool BeatsEqual(IReadOnlyList<BeatNote?> a, IReadOnlyList<BeatNote?> b)
    {
        if (a.Count != b.Count)
            return false;
        for (int i = 0; i < a.Count; i++)
        {
            if (a[i] != b[i])
                return false;
        }
        return true;
    }
}
