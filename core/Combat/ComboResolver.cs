using System.Collections.Generic;
using System.Linq;

namespace Rythoom.Core.Combat;

public enum ClickInput
{
    Left,
    Right,
}

/// <summary>좌/우클릭 조합 스킬 하나의 정의. 예: [불, 바람, 바람, 불] -> "화염 토네이도".</summary>
public sealed record ComboDefinition(string SkillId, IReadOnlyList<string> ElementSequence);

/// <summary>
/// 최근 입력된 원소 시퀀스를 등록된 콤보 목록과 대조해 매치되는 스킬을 찾는다.
/// 타이밍 판정(Perfect/Good/Miss)은 BeatTimingWindow가 담당하고, 이 클래스는
/// "타이밍상 유효했던 입력들의 원소 순서"만 받아서 콤보를 매칭한다.
/// </summary>
public sealed class ComboResolver
{
    private readonly List<ComboDefinition> _combos;

    public ComboResolver(IEnumerable<ComboDefinition> combos)
    {
        _combos = combos.ToList();
    }

    /// <summary>
    /// recentElements: 시간순 최근 입력 원소 ID 시퀀스 (버퍼 윈도우는 Adapter가 관리).
    /// 등록된 콤보 중 시퀀스 끝부분이 일치하는 것이 있으면 반환.
    /// </summary>
    public ComboDefinition? TryResolve(IReadOnlyList<string> recentElements)
    {
        foreach (var combo in _combos)
        {
            if (EndsWith(recentElements, combo.ElementSequence))
                return combo;
        }
        return null;
    }

    private static bool EndsWith(IReadOnlyList<string> sequence, IReadOnlyList<string> suffix)
    {
        if (suffix.Count > sequence.Count) return false;
        int offset = sequence.Count - suffix.Count;
        for (int i = 0; i < suffix.Count; i++)
        {
            if (sequence[offset + i] != suffix[i]) return false;
        }
        return true;
    }
}
