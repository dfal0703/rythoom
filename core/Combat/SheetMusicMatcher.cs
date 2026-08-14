using System.Collections.Generic;

namespace Rythoom.Core.Combat;

/// <summary>
/// 한 마디 동안 실제로 입력된 눈금별 원소/무기(recordedBeats, 정박+엇박 8칸)가 현재
/// 로드아웃 프리셋의 4개 슬롯 중 어느 악보와 정확히 일치하는지 찾는다.
/// Godot을 전혀 참조하지 않는 순수 로직 — Adapter(PlayerCombat)가 매 마디 끝(라벨
/// 3.7)에 호출해서 매치된 SkillId로 실제 효과를 발동시킨다.
///
/// slots는 SheetMusicPreset.Slots(예전 원소 페어 로드아웃)와 WeaponSheetMusicPreset.Slots
/// (무기 로드아웃) 양쪽 모두 그대로 넘길 수 있다 — 이 알고리즘은 "4개 악보 후보 중
/// recordedBeats와 정확히 같은 게 있는지"만 보므로 프리셋이 원소 페어든 무기든 신경
/// 쓰지 않는다.
/// </summary>
public static class SheetMusicMatcher
{
    public static SheetMusic? Match(IReadOnlyList<SheetMusic>? slots, IReadOnlyList<BeatNote?> recordedBeats)
    {
        if (slots is null)
            return null;

        foreach (var sheet in slots)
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
