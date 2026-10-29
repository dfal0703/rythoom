using System.Globalization;

namespace Rythoom.Core.Progression;

/// <summary>스탯의 표시 이름과, 선택지 카드에 보여줄 "이번에 오르는 양"/"지금까지 오른 양" 문구.
/// 증가량 숫자는 PlayerStats의 상수에 희귀도 배율을 곱해서 만들어 문구와 실제 효과가 어긋나지 않는다.</summary>
public static class StatDescriptions
{
    public static string NameOf(StatKind stat) => stat switch
    {
        StatKind.MoveSpeed => "이동 속도",
        StatKind.MaxHealth => "최대 체력",
        StatKind.HealthRegen => "체력 재생",
        StatKind.Defense => "방어력",
        StatKind.ExperienceGain => "경험치 획득량",
        StatKind.PickupRange => "경험치 획득 범위",
        StatKind.Dodge => "회피 확률",
        StatKind.CritChance => "치명타 확률",
        StatKind.CritDamage => "치명타 피해",
        _ => stat.ToString(),
    };

    /// <summary>해당 희귀도로 한 번 올렸을 때 오르는 양.</summary>
    public static string IncreaseText(StatKind stat, Rarity rarity = Rarity.Common)
    {
        double m = RarityInfo.StatMultiplier(rarity);
        return stat switch
        {
            StatKind.MoveSpeed => $"이동 속도 +{Percent(PlayerStats.MoveSpeedBonusPerPoint * m)}",
            StatKind.MaxHealth => $"최대 체력 +{Number(PlayerStats.MaxHealthBonusPerPoint * m)} (그만큼 즉시 회복)",
            StatKind.HealthRegen => $"초당 체력 재생 +{Number(PlayerStats.HealthRegenPerPoint * m)}",
            StatKind.Defense => $"받는 피해 -{Percent(1.0 - System.Math.Pow(PlayerStats.DamageTakenFactorPerPoint, m))}",
            StatKind.ExperienceGain => $"경험치 획득량 +{Percent(PlayerStats.ExperienceGainBonusPerPoint * m)}",
            StatKind.PickupRange => $"경험치 획득 범위 +{Percent(PlayerStats.PickupRangeBonusPerPoint * m)}",
            StatKind.Dodge => $"회피 확률 +{Percent(PlayerStats.DodgeChancePerPoint * m)}",
            StatKind.CritChance => $"치명타 확률 +{Percent(PlayerStats.CritChancePerPoint * m)}",
            StatKind.CritDamage => $"치명타 피해 +{Percent(PlayerStats.CritDamagePerPoint * m)}",
            _ => "",
        };
    }

    /// <summary>지금까지 올린 합계 — 아직 안 올렸으면 "아직 없음".</summary>
    public static string CurrentText(StatKind stat, PlayerStats stats)
    {
        if (stats.PointsOf(stat) <= 0.0)
            return "현재: 아직 없음";

        return stat switch
        {
            StatKind.MoveSpeed => $"현재: +{Percent(stats.MoveSpeedMultiplier - 1.0)}",
            StatKind.MaxHealth => $"현재: +{Number(stats.MaxHealthBonus)}",
            StatKind.HealthRegen => $"현재: 초당 {Number(stats.HealthRegenPerSecond)}",
            StatKind.Defense => $"현재: 받는 피해 {Percent(stats.DamageTakenMultiplier)}",
            StatKind.ExperienceGain => $"현재: +{Percent(stats.ExperienceMultiplier - 1.0)}",
            StatKind.PickupRange => $"현재: +{Percent(stats.PickupRangeMultiplier - 1.0)}",
            StatKind.Dodge => $"현재: {Percent(stats.DodgeChance)}" + (stats.DodgeChance >= PlayerStats.MaxDodgeChance ? " (최대)" : ""),
            StatKind.CritChance => $"현재: {Percent(stats.CritChance)}" + (stats.CritChance >= PlayerStats.MaxCritChance ? " (최대)" : ""),
            StatKind.CritDamage => $"현재: 치명타 {Number(stats.CritMultiplier)}배",
            _ => "",
        };
    }

    private static string Percent(double fraction) =>
        (fraction * 100.0).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    private static string Number(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
