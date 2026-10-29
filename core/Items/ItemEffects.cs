namespace Rythoom.Core.Items;

/// <summary>
/// 아이템 효과의 수치 — 아이템별 단계(1~MaxLevel)에서 실제 값을 뽑는다. 숫자는 전부 여기 한 곳에 두고
/// Adapter(Enemy, PlayerHealth, PlayerHurtZone)가 단계를 넘겨 읽는다. 설명 문구(ItemDescriptions)도 같은
/// 값을 참조해서 문구와 실제 효과가 어긋나지 않는다. 0단계(없음)는 항상 효과 없음(0)이다.
/// Godot에 의존하지 않는다.
/// </summary>
public static class ItemEffects
{
    /// <summary>같은 아이템을 중첩할 수 있는 최대 단계.</summary>
    public const int MaxLevel = 3;

    // 독 — 맞을 때마다 지속시간이 갱신되고, 틱마다 초당 피해 × 틱 간격만큼 준다.
    public const double PoisonDpsPerLevel = 3.0;
    public const double PoisonDurationSeconds = 3.0;
    public const double PoisonTickSeconds = 0.5;
    public static double PoisonDps(int level) => PoisonDpsPerLevel * level;

    // 흡혈 — 실제로 준 피해(남은 체력을 넘는 초과분 제외)의 비율.
    public const double LifestealFractionPerLevel = 0.01;
    public static double LifestealFraction(int level) => LifestealFractionPerLevel * level;

    // 밀치기 — 한 번 맞을 때마다 수평 속도를 더하고, 합쳐진 속도는 최대값에서 자른다. 속도는
    // 초당 DecayPerSecond의 지수로 줄어든다(밀려나는 거리 ≈ 속도 / 감쇠).
    public const double KnockbackSpeedPerLevel = 3.0;
    public const double KnockbackMaxSpeed = 9.0;
    public const double KnockbackDecayPerSecond = 8.0;
    public static double KnockbackImpulse(int level) => KnockbackSpeedPerLevel * level;

    // 보호막 — 쿨타임마다 보호막이 최대치로 다시 채워진다.
    public const double ShieldAmountPerLevel = 20.0;
    public const double ShieldBaseCooldownSeconds = 14.0;
    public const double ShieldCooldownReductionPerLevel = 2.0;
    public static double ShieldAmount(int level) => ShieldAmountPerLevel * level;
    public static double ShieldCooldownSeconds(int level) =>
        ShieldBaseCooldownSeconds - ShieldCooldownReductionPerLevel * level;

    // 처형 — 최대 체력 대비 이 비율 이하로 떨어진 몬스터는 즉사한다.
    public const double ExecuteFractionPerLevel = 0.08;
    public static double ExecuteFraction(int level) => ExecuteFractionPerLevel * level;

    // 가시 — 접촉 피해를 준 몬스터에게 되돌려주는 고정 피해.
    public const double ThornsDamagePerLevel = 8.0;
    public static double ThornsDamage(int level) => ThornsDamagePerLevel * level;

    // 부활 — 단계가 남은 부활 횟수다. 부활하면 최대 체력의 일부로 되살아나고 잠시 무적이며, 주변
    // 몬스터가 밀려난다(밀려나는 거리 ≈ 속도 / KnockbackDecayPerSecond).
    public const double ReviveHealthFraction = 0.5;
    public const double ReviveInvulnerableSeconds = 3.0;
    public const double ReviveShoveRadius = 12.0;
    public const double ReviveShoveSpeed = 40.0;

    // 슬로우 — 맞은 몬스터의 이동 속도가 단계당 이 비율만큼 줄고, 맞을 때마다 지속시간이 갱신된다.
    public const double SlowFractionPerLevel = 0.15;
    public const double SlowDurationSeconds = 2.0;
    public static double SlowFraction(int level) => SlowFractionPerLevel * level;

    // 시간 정지 — 쿨타임마다 자동으로 발동해 몬스터가 굳는다(굳은 몬스터는 움직이지도 접촉 피해를 주지도 않는다).
    public const double TimeStopCooldownSeconds = 30.0;
    public static double TimeStopDurationSeconds(int level) => 1.0 + level;

    // 유도 미사일 — 쿨타임마다 단계 수만큼 나가 각자 가까운 몬스터를 쫓아가 폭발한다.
    public const double MissileCooldownSeconds = 10.0;
    public const double MissileDamage = 40.0;
    public const double MissileSplashRadius = 3.5;
    public const double MissileSpeed = 22.0;
    public const double MissileRange = 60.0;
    public static int MissileCount(int level) => level;

    // 질주 — 피해를 받으면 지속시간 동안 이동 속도가 단계당 이 비율만큼 오른다(맞을 때마다 갱신).
    public const double HitSpeedDurationSeconds = 3.0;
    public const double HitSpeedBonusPerLevel = 0.2;
    public static double HitSpeedBonus(int level) => HitSpeedBonusPerLevel * level;

    // 무적 시간 — 몬스터 접촉 피해를 받은 뒤 다음 접촉 피해까지의 간격이 이만큼(초) 늘어난다.
    public const double HitInvulnerabilityPerLevel = 0.5;
    public static double HitInvulnerabilityBonusSeconds(int level) => HitInvulnerabilityPerLevel * level;

    /// <summary>아이템 종류마다 고정된 희귀도 — 상자에서 나올 확률(RarityInfo.ItemWeight)과 카드 색이 이걸로 정해진다.</summary>
    public static Rarity RarityOf(ItemKind item) => item switch
    {
        ItemKind.Poison => Rarity.Common,
        ItemKind.Knockback => Rarity.Common,
        ItemKind.Thorns => Rarity.Common,
        ItemKind.Slow => Rarity.Common,
        ItemKind.Lifesteal => Rarity.Rare,
        ItemKind.Shield => Rarity.Rare,
        ItemKind.HitSpeed => Rarity.Rare,
        ItemKind.HitInvulnerability => Rarity.Rare,
        ItemKind.Execute => Rarity.Epic,
        ItemKind.Missile => Rarity.Epic,
        ItemKind.Revive => Rarity.Legendary,
        ItemKind.TimeStop => Rarity.Legendary,
        _ => Rarity.Common,
    };
}
