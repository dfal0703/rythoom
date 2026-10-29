using Rythoom.Core.Items;

namespace Rythoom.Core.Progression;

/// <summary>선택 화면이 열린 계기 — 레벨업(LevelUpChoicePolicy가 선택지를 정한다), 스탯
/// 제단(StatChoicePolicy가 정한다), 부서진 상자(받을지 말지 — 아이템은 열릴 때 뽑는다).</summary>
public enum ChoiceSource
{
    LevelUp,
    StatAltar,
    Chest,
}

/// <summary>열리길 기다리는 선택 하나 — Level은 레벨업일 때만 의미가 있다.</summary>
public readonly record struct PendingChoice(ChoiceSource Source, int Level);

public enum LevelUpChoiceKind
{
    /// <summary>아직 해금하지 않은 악보를 슬롯에 해금한다.</summary>
    UnlockSheet,
    /// <summary>이미 해금한 스킬을 한 단계 강화한다.</summary>
    EnhanceSkill,
    /// <summary>캐릭터 기본 스탯 하나를 올린다(스탯 제단).</summary>
    StatBoost,
    /// <summary>상자에서 나온 아이템을 받는다(이미 가졌으면 한 단계 강해진다).</summary>
    TakeItem,
    /// <summary>상자에서 나온 아이템을 받지 않는다 — "안목"이 있으면 거절 횟수가 쌓인다.</summary>
    DeclineItem,
    /// <summary>더 강화할 게 없는 해금 스킬의 피해를 늘린다 — 횟수 제한 없이 쌓인다.</summary>
    BoostDamage,
}

/// <summary>선택지 하나 — 어떤 종류(Kind)의 보상인지, 스킬 보상이면 어느 스킬(SkillId)인지,
/// 스탯 보상이면 어느 스탯(Stat)을 어떤 희귀도(Rarity)로 올리는지, 아이템 보상이면 어느 아이템(Item)인지.
/// 아이템의 희귀도는 종류마다 고정이라 여기 싣지 않는다(ItemEffects.RarityOf).</summary>
public readonly record struct LevelUpChoice(
    LevelUpChoiceKind Kind, string SkillId, StatKind Stat = default, ItemKind Item = default, Rarity Rarity = default)
{
    public static LevelUpChoice ForStat(StatKind stat, Rarity rarity = Rarity.Common) =>
        new(LevelUpChoiceKind.StatBoost, "", stat, Rarity: rarity);

    public static LevelUpChoice Take(ItemKind item) => new(LevelUpChoiceKind.TakeItem, "", Item: item);

    /// <summary>받지 않는 선택지 — 어느 아이템을 거절하는지 카드에 보여줄 수 있게 item을 들고 있다.</summary>
    public static LevelUpChoice Decline(ItemKind item) => new(LevelUpChoiceKind.DeclineItem, "", Item: item);
}
