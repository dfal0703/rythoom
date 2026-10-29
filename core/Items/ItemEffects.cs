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
    public const double ThornsDamagePerLevel = 20.0;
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

    // 미사일은 플레이어 앞 허공에 먼저 나타나 목표를 겨누다가 MissileLaunchDelaySeconds 뒤에 점화해 날아간다. 여러 발이면
    // 앞쪽 부채꼴로 MissileSpawnSpread(m) 간격씩 벌려 놓는다.
    public const double MissileSpawnDistance = 2.2;
    public const double MissileSpawnSpread = 0.9;
    public const double MissileLaunchDelaySeconds = 0.6;

    // 질주 — 피해를 받으면 지속시간 동안 이동 속도가 단계당 이 비율만큼 오른다(맞을 때마다 갱신).
    public const double HitSpeedDurationSeconds = 3.0;
    /// <summary>질주가 끝나기 전 이 시간(초) 동안 화면 연출(바람 줄기·시야 넓어짐)이 서서히 잦아든다.</summary>
    public const double HitSpeedFadeOutSeconds = 0.6;
    public const double HitSpeedBonusPerLevel = 0.2;
    public static double HitSpeedBonus(int level) => HitSpeedBonusPerLevel * level;

    // 무적 시간 — 몬스터 접촉 피해를 받은 뒤 다음 접촉 피해까지의 간격이 이만큼(초) 늘어난다.
    public const double HitInvulnerabilityPerLevel = 0.5;
    public static double HitInvulnerabilityBonusSeconds(int level) => HitInvulnerabilityPerLevel * level;

    // 안목 — 아이템을 받지 않을 때마다 "받지 않은 횟수"(최대 DiscernmentMaxDeclines)가 쌓이고, 쌓인 만큼 상자에서 좋은 아이템이
    // 나올 확률이 오른다(RarityInfo.ItemLuckMultiplier). 한 번당 오르는 정도는 단계에 비례한다.
    public const int DiscernmentMaxDeclines = 10;
    public const double DiscernmentLuckPerDecline = 0.1;
    public static double DiscernmentLuck(int level, int declines) =>
        DiscernmentLuckPerDecline * level * System.Math.Min(declines, DiscernmentMaxDeclines);

    // 산탄총 전용 — 산탄총 탄은 펠릿(Projectile)과 지뢰(ShotgunMine) 모두 같은 효과를 받는다.
    public const string ShotgunWeaponId = "shotgun";

    /// <summary>탄속 — 단계당 이 비율만큼 탄이 빨라진다.</summary>
    public const double BulletSpeedBonusPerLevel = 0.25;
    public static double BulletSpeedMultiplier(int level) => 1.0 + BulletSpeedBonusPerLevel * level;

    /// <summary>탄창 — 단계당 최대 잔탄이 이만큼 는다(늘어난 만큼 잔탄도 같이 찬다).</summary>
    public const int MagazineBonusPerLevel = 2;
    public static int MagazineBonus(int level) => MagazineBonusPerLevel * level;

    /// <summary>산탄 개수 — 단계당 한 번에 나가는 펠릿이 이만큼 는다(개당 피해는 그대로).</summary>
    public const int PelletBonusPerLevel = 3;
    public static int PelletBonus(int level) => PelletBonusPerLevel * level;

    /// <summary>탄퍼짐 — 단계당 퍼짐 각도가 이 비율만큼 줄고, MinSpreadMultiplier 밑으로는 내려가지 않는다.</summary>
    public const double SpreadReductionPerLevel = 0.15;
    public const double MinSpreadMultiplier = 0.4;
    public static double SpreadMultiplier(int level) => System.Math.Max(MinSpreadMultiplier, 1.0 - SpreadReductionPerLevel * level);

    /// <summary>재장전 중 이동 속도 — 단계당 이 비율만큼 오른다.</summary>
    public const double ReloadSpeedBonusPerLevel = 0.2;
    public static double ReloadSpeedBonus(int level) => ReloadSpeedBonusPerLevel * level;

    /// <summary>이 아이템이 특정 무기 전용이면 그 무기 ID, 아니면 null.</summary>
    public static string? WeaponOf(ItemKind item) => ItemCatalog.InfoOf(item).WeaponId;

    /// <summary>지금 장착한 무기로 이 아이템이 상자에서 나올 수 있는지 — 무기 전용 아이템은 그 무기일 때만.</summary>
    public static bool IsAvailableFor(ItemKind item, string? equippedWeaponId) =>
        WeaponOf(item) is not { } weaponId || weaponId == equippedWeaponId;

    /// <summary>아이템 종류마다 고정된 희귀도 — 상자에서 나올 확률(RarityInfo.ItemWeight)과 카드 색이 이걸로 정해진다.</summary>
    public static Rarity RarityOf(ItemKind item) => ItemCatalog.InfoOf(item).Rarity;

    /// <summary>쿨타임마다 저절로 발동하는 아이템의 쿨타임(초) — 그런 아이템이 아니면 null. 쿨타임을 센 만큼을 HUD가
    /// 막대로 보여 주는지(ItemBar)와 발동 타이머(ItemAbilityRunner)가 이 값 하나를 같이 쓴다.</summary>
    public static double? CooldownSecondsOf(ItemKind item) => item switch
    {
        ItemKind.TimeStop => TimeStopCooldownSeconds,
        ItemKind.Missile => MissileCooldownSeconds,
        _ => null,
    };
}
