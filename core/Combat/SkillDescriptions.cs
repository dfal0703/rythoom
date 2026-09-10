using System.Collections.Generic;

namespace Rythoom.Core.Combat;

/// <summary>
/// SheetMusic.SkillId → 사람이 읽는 짧은 설명. F1 스킬 가이드(SkillGuideHud)가 이 표를
/// 참조해 각 악보 스킬의 설명을 보여준다. 새 콤보가 추가되면(WeaponSheetMusicLibrary에
/// 새 SheetMusic 등록) 여기에도 설명을 같이 추가할 것 — 안 그러면 가이드에 SkillId가
/// 그대로 노출된다(Find가 못 찾으면 호출 쪽이 SkillId를 그대로 표시하는 폴백을 씀).
/// </summary>
public static class SkillDescriptions
{
    private static readonly Dictionary<string, string> Descriptions = new()
    {
        ["shotgun_boost"] = "산탄 강화 — 단일 노트 후 롱노트. 재발동마다 데미지 배율이 오르는 버프(최대 3단계).",
        ["shotgun_mine"] = "지뢰탄 — 롱노트 후 단일 노트 둘. 다음 한 발이 산탄 지뢰로 충전되어, 적중 시 즉시 폭발하고 빗나가면 착지해 지뢰로 무장.",
        ["shotgun_spray"] = "산탄 난사 — 마디 뒷부분에 단일 노트 넷. 탄창을 가득 채우고 잠깐 동안 자동으로 연사.",
        ["shotgun_impact"] = "충격탄 — 마디 전체를 잇는 롱노트. 주변 몬스터를 끌어당기고, 그 반동으로 플레이어가 반대 방향으로 튕겨나감.",
    };

    public static string? Find(string skillId) => Descriptions.GetValueOrDefault(skillId);
}
