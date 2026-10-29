using System;

namespace Rythoom.Core.Progression;

/// <summary>
/// 한 판 동안 스탯 제단에서 올린 기본 스탯. 스탯마다 쌓인 "점수"(PointsOf)만 기억하고, 실제로 적용할 값은
/// 아래 계산 프로퍼티가 점수에서 뽑는다 — 이동 속도/체력/경험치/치명타 같은 소비처가 값을 직접 읽는다.
/// 한 번 고를 때 오르는 점수는 희귀도 배율(RarityInfo.StatMultiplier)이라 일반은 1점, 전설은 3.5점이다.
/// 1점당 증가량(…PerPoint 상수)이 수치의 단일 출처다. Godot에 의존하지 않는다.
/// </summary>
public sealed class PlayerStats
{
    public const double MoveSpeedBonusPerPoint = 0.08;
    public const double MaxHealthBonusPerPoint = 20.0;
    public const double HealthRegenPerPoint = 0.5;
    /// <summary>방어력 1점마다 받는 피해에 곱해지는 배율 — 곱연산이라 아무리 쌓아도 0이 되지 않는다.</summary>
    public const double DamageTakenFactorPerPoint = 0.9;
    public const double ExperienceGainBonusPerPoint = 0.15;
    public const double PickupRangeBonusPerPoint = 0.30;
    public const double DodgeChancePerPoint = 0.04;
    /// <summary>회피 확률의 상한 — 이 이상은 쌓아도 오르지 않는다.</summary>
    public const double MaxDodgeChance = 0.6;
    public const double CritChancePerPoint = 0.05;
    public const double MaxCritChance = 1.0;
    /// <summary>치명타 피해 배율의 기본값 — 치명타 피해 스탯이 여기에 더해진다.</summary>
    public const double BaseCritMultiplier = 1.5;
    public const double CritDamagePerPoint = 0.15;

    private readonly double[] _points = new double[Enum.GetValues<StatKind>().Length];
    private readonly int[] _picks = new int[Enum.GetValues<StatKind>().Length];

    /// <summary>스탯에 쌓인 점수 — 올린 적이 없으면 0.</summary>
    public double PointsOf(StatKind stat) => _points[(int)stat];

    /// <summary>스탯을 몇 번 골랐는지.</summary>
    public int PicksOf(StatKind stat) => _picks[(int)stat];

    /// <summary>스탯을 희귀도만큼 올리고 이번에 더한 점수를 반환한다.</summary>
    public double Add(StatKind stat, Rarity rarity = Rarity.Common)
    {
        double points = RarityInfo.StatMultiplier(rarity);
        _points[(int)stat] += points;
        _picks[(int)stat]++;
        return points;
    }

    public void Clear()
    {
        Array.Clear(_points);
        Array.Clear(_picks);
    }

    /// <summary>이동 속도에 곱하는 배율(1 = 기본).</summary>
    public double MoveSpeedMultiplier => 1.0 + MoveSpeedBonusPerPoint * PointsOf(StatKind.MoveSpeed);

    /// <summary>기본 최대 체력에 더하는 값.</summary>
    public double MaxHealthBonus => MaxHealthBonusPerPoint * PointsOf(StatKind.MaxHealth);

    /// <summary>초당 체력 재생량.</summary>
    public double HealthRegenPerSecond => HealthRegenPerPoint * PointsOf(StatKind.HealthRegen);

    /// <summary>받는 피해에 곱하는 배율(1 = 기본, 작을수록 덜 맞는다).</summary>
    public double DamageTakenMultiplier => Math.Pow(DamageTakenFactorPerPoint, PointsOf(StatKind.Defense));

    /// <summary>얻는 경험치에 곱하는 배율.</summary>
    public double ExperienceMultiplier => 1.0 + ExperienceGainBonusPerPoint * PointsOf(StatKind.ExperienceGain);

    /// <summary>경험치 오브 획득 범위에 곱하는 배율.</summary>
    public double PickupRangeMultiplier => 1.0 + PickupRangeBonusPerPoint * PointsOf(StatKind.PickupRange);

    /// <summary>받는 피해를 피할 확률(0~MaxDodgeChance).</summary>
    public double DodgeChance => Math.Min(MaxDodgeChance, DodgeChancePerPoint * PointsOf(StatKind.Dodge));

    /// <summary>무기 공격이 치명타일 확률(0~MaxCritChance).</summary>
    public double CritChance => Math.Min(MaxCritChance, CritChancePerPoint * PointsOf(StatKind.CritChance));

    /// <summary>치명타일 때 피해에 곱하는 배율.</summary>
    public double CritMultiplier => BaseCritMultiplier + CritDamagePerPoint * PointsOf(StatKind.CritDamage);
}
