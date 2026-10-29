using System;

namespace Rythoom.Core;

/// <summary>스탯 증가와 아이템에 붙는 희귀도 — 스탯은 뽑힐 때마다 희귀도가 정해져 증가량이 달라지고, 아이템은
/// 종류마다 고유한 희귀도가 하나씩 정해져 있다(ItemEffects.RarityOf).</summary>
public enum Rarity
{
    Common,
    Rare,
    Epic,
    Legendary,
}

/// <summary>희귀도별 표시 이름, 스탯 증가량 배율, 뽑힐 상대 확률. 숫자는 전부 여기 한 곳에 둔다.
/// Godot에 의존하지 않는다.</summary>
public static class RarityInfo
{
    private static readonly Rarity[] All = Enum.GetValues<Rarity>();

    public static string NameOf(Rarity rarity) => rarity switch
    {
        Rarity.Common => "일반",
        Rarity.Rare => "희귀",
        Rarity.Epic => "영웅",
        Rarity.Legendary => "전설",
        _ => rarity.ToString(),
    };

    /// <summary>스탯 1회 증가량에 곱하는 배율 — 일반이 기준(1)이다.</summary>
    public static double StatMultiplier(Rarity rarity) => rarity switch
    {
        Rarity.Common => 1.0,
        Rarity.Rare => 1.5,
        Rarity.Epic => 2.25,
        Rarity.Legendary => 3.5,
        _ => 1.0,
    };

    /// <summary>스탯 선택지 카드 하나의 희귀도가 이것으로 정해질 상대 확률(합 100).</summary>
    public static double StatWeight(Rarity rarity) => rarity switch
    {
        Rarity.Common => 60.0,
        Rarity.Rare => 28.0,
        Rarity.Epic => 10.0,
        Rarity.Legendary => 2.0,
        _ => 0.0,
    };

    /// <summary>상자에서 이 희귀도의 아이템이 나올 상대 확률(합 100) — 희귀도를 먼저 뽑고, 그 안에서는 같은 확률이다.</summary>
    public static double ItemWeight(Rarity rarity) => rarity switch
    {
        Rarity.Common => 50.0,
        Rarity.Rare => 30.0,
        Rarity.Epic => 15.0,
        Rarity.Legendary => 5.0,
        _ => 0.0,
    };

    /// <summary>행운(luck)이 있을 때 상자 아이템 확률(ItemWeight)에 곱하는 배율 — 일반은 그대로이고 희귀도가 높을수록
    /// 더 많이 늘어난다(희귀 ×(1+luck), 영웅 ×(1+2·luck), 전설 ×(1+3·luck)).</summary>
    public static double ItemLuckMultiplier(Rarity rarity, double luck) => 1.0 + luck * (int)rarity;

    /// <summary>스탯 카드 하나의 희귀도를 확률(StatWeight)대로 뽑는다.</summary>
    public static Rarity RollStat(Random random) => Roll(random, StatWeight, null);

    /// <summary>available에 든 희귀도만 대상으로 ItemWeight(와 luck의 배율)대로 하나 뽑는다.</summary>
    public static Rarity RollItem(Random random, Func<Rarity, bool> available, double luck = 0.0) =>
        Roll(random, rarity => ItemWeight(rarity) * ItemLuckMultiplier(rarity, luck), available);

    private static Rarity Roll(Random random, Func<Rarity, double> weight, Func<Rarity, bool>? available)
    {
        double total = 0.0;
        foreach (var rarity in All)
            if (available is null || available(rarity))
                total += weight(rarity);

        double pick = random.NextDouble() * total;
        Rarity last = Rarity.Common;
        foreach (var rarity in All)
        {
            if (available is not null && !available(rarity))
                continue;
            last = rarity;
            pick -= weight(rarity);
            if (pick < 0.0)
                return rarity;
        }
        return last;
    }
}
