using System.Collections.Generic;

namespace Rythoom.Core.Combat;

/// <summary>
/// SheetMusic.SkillId → 사람이 읽는 이름/짧은 설명. F1 스킬 가이드(SkillGuideHud)와 레벨업
/// 선택지(LevelUpScreen)가 이 표를 참조한다. 새 콤보가 추가되면(WeaponSheetMusicLibrary에
/// 새 SheetMusic 등록) 여기에도 이름과 설명을 같이 추가할 것 — 안 그러면 SkillId가 그대로
/// 노출된다(Find가 못 찾으면 호출 쪽이 SkillId를 그대로 표시하는 폴백을 씀).
/// </summary>
public static class SkillDescriptions
{
    private const string NameSeparator = " — ";

    private static readonly Dictionary<string, string> Names = new()
    {
        ["shotgun_boost"] = "산탄 강화",
        ["shotgun_mine"] = "지뢰탄",
        ["shotgun_spray"] = "산탄 난사",
        ["shotgun_impact"] = "충격탄",
    };

    private static readonly Dictionary<string, string> Descriptions = new()
    {
        ["shotgun_boost"] = "산탄 강화 — 단일 노트 후 롱노트. 일정 시간 데미지가 오르는 버프. 재발동하면 지속시간이 갱신된다.",
        ["shotgun_mine"] = "지뢰탄 — 롱노트 후 단일 노트 둘. 다음 한 발이 산탄 지뢰로 충전되어, 적중 시 즉시 폭발하고 빗나가면 착지해 지뢰로 무장.",
        ["shotgun_spray"] = "산탄 난사 — 마디 뒷부분에 단일 노트 넷. 탄창을 가득 채우고 잠깐 동안 자동으로 연사.",
        ["shotgun_impact"] = "충격탄 — 마디 전체를 잇는 롱노트. 주변 몬스터를 끌어당기고, 그 반동으로 플레이어가 반대 방향으로 튕겨나감.",
    };

    private const double BlackHoleDotPercentPerSecond =
        SkillEnhancementEffects.BlackHoleTickBlastMultiplier / SkillEnhancementEffects.BlackHoleTickIntervalSeconds * 100.0;

    /// <summary>스킬 강화 단계별 효과 문구 — 배열 인덱스 0이 첫 번째 강화. 길이는
    /// SkillEnhancements.MaxLevelOf와 같아야 한다.</summary>
    private static readonly Dictionary<string, string[]> EnhancementSteps = new()
    {
        ["shotgun_boost"] = new[]
        {
            "중첩 — 재발동하면 단계가 쌓인다. 최대 2단계(데미지 2.0배).",
            "고중첩 — 최대 3단계까지 쌓인다(데미지 2.5배).",
        },
        ["shotgun_mine"] = new[]
        {
            $"대형 지뢰 — 지뢰 폭발 범위가 {SkillEnhancementEffects.MineBaseExplosionRadius:0.#}m에서 {SkillEnhancementEffects.MineEnlargedExplosionRadius:0.#}m로 커진다.",
            $"여진 — 지뢰가 터진 자리에서 {SkillEnhancementEffects.MineAftershockDelaySeconds:0.#}초 뒤 {SkillEnhancementEffects.MineAftershockRadiusMultiplier:0.#}배 넓은 폭발이 한 번 더 일어난다(피해 {SkillEnhancementEffects.MineAftershockDamageMultiplier * 100:0}%).",
        },
        ["shotgun_spray"] = new[]
        {
            $"속사 — 난사의 연사 간격이 {SkillEnhancementEffects.SprayBaseIntervalSeconds:0.##}초에서 {SkillEnhancementEffects.SprayFastIntervalSeconds:0.##}초로 짧아진다.",
            "냉각 총열 — 난사가 끝난 뒤의 과열 재장전 페널티가 사라진다(탄창은 비지만 평소 속도로 재장전).",
        },
        ["shotgun_impact"] = new[]
        {
            $"블랙홀 — 충격파가 퍼진 자리에 블랙홀이 {SkillEnhancementEffects.BlackHoleDurationSeconds:0.#}초 동안 남아, 반경 {SkillEnhancementEffects.BlackHoleRadius:0.#}m 안의 몬스터를 계속 끌어당기며 초당 산탄 한 번 분량의 {BlackHoleDotPercentPerSecond:0}%만큼 지속 피해를 준다.",
            $"붕괴 — 블랙홀이 {SkillEnhancementEffects.BlackHoleCollapsingDurationSeconds:0.#}초로 오래 유지되고(지속 피해도 그만큼 이어진다), 사라지는 순간 폭발해 모여 있던 몬스터에게 산탄 한 번 분량의 피해를 준다.",
        },
    };

    /// <summary>모든 강화를 끝낸 뒤 나오는 "피해 증가" 선택지의 효과 문구.</summary>
    public static string DamageBoostText(string skillId)
    {
        double percent = SkillEnhancements.DamageBoostPerLevel * 100.0;
        return skillId == "shotgun_boost"
            ? $"버프 중 피해 배율이 {percent:0}% 더 커진다. 계속 쌓인다."
            : $"{NameOf(skillId)}의 피해가 {percent:0}% 늘어난다. 계속 쌓인다.";
    }

    public static string? Find(string skillId) => Descriptions.GetValueOrDefault(skillId);

    /// <summary>스킬의 표시 이름 — 등록이 없으면 SkillId 그대로.</summary>
    public static string NameOf(string skillId) => Names.GetValueOrDefault(skillId, skillId);

    /// <summary>Find의 설명에서 앞의 "이름 — " 부분을 뗀 본문 — 이름을 따로 보여주는
    /// 화면용. 등록이 없으면 null.</summary>
    public static string? FindDetail(string skillId)
    {
        string? description = Find(skillId);
        if (description is null)
            return null;

        int separatorIndex = description.IndexOf(NameSeparator, System.StringComparison.Ordinal);
        return separatorIndex < 0 ? description : description[(separatorIndex + NameSeparator.Length)..];
    }

    /// <summary>스킬을 level번째(1부터)로 강화했을 때의 효과 문구 — 등록이 없으면 null.</summary>
    public static string? FindEnhancement(string skillId, int level) =>
        EnhancementSteps.TryGetValue(skillId, out var steps) && level >= 1 && level <= steps.Length
            ? steps[level - 1]
            : null;
}
