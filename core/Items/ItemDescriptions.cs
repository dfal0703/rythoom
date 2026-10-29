using System.Globalization;

namespace Rythoom.Core.Items;

/// <summary>아이템의 표시 이름/한 글자 기호(HUD 아이콘용, 값은 ItemCatalog)/단계별 효과 문구. 문구의 숫자는 ItemEffects에서 읽는다.</summary>
public static class ItemDescriptions
{
    public static string NameOf(ItemKind item) => ItemCatalog.InfoOf(item).Name;

    /// <summary>HUD 아이콘 칸 안에 쓰는 한 글자.</summary>
    public static string GlyphOf(ItemKind item) => ItemCatalog.InfoOf(item).Glyph;

    /// <summary>해당 단계에서 아이템이 하는 일.</summary>
    public static string Describe(ItemKind item, int level) => item switch
    {
        ItemKind.Poison =>
            $"모든 공격이 독을 건다 — 초당 {Number(ItemEffects.PoisonDps(level))} 피해, {Number(ItemEffects.PoisonDurationSeconds)}초 지속(맞을 때마다 갱신).",
        ItemKind.Lifesteal =>
            $"공격으로 준 피해의 {Percent(ItemEffects.LifestealFraction(level))}만큼 체력을 회복한다.",
        ItemKind.Knockback =>
            $"공격에 맞은 몬스터가 뒤로 밀려난다(충격 {Number(ItemEffects.KnockbackImpulse(level))} m/s).",
        ItemKind.Shield =>
            $"{Number(ItemEffects.ShieldCooldownSeconds(level))}초마다 {Number(ItemEffects.ShieldAmount(level))}만큼의 피해를 막는 보호막이 생긴다.",
        ItemKind.Execute =>
            $"체력이 {Percent(ItemEffects.ExecuteFraction(level))} 이하인 몬스터는 즉사한다.",
        ItemKind.Thorns =>
            $"몬스터에게 접촉 피해를 받으면 그 몬스터에게 {Number(ItemEffects.ThornsDamage(level))} 피해를 되돌려준다.",
        ItemKind.Revive =>
            $"죽으면 체력 {Percent(ItemEffects.ReviveHealthFraction)}로 부활한다(남은 {level}회). {Number(ItemEffects.ReviveInvulnerableSeconds)}초 무적, 주변 몬스터를 밀어낸다.",
        ItemKind.Slow =>
            $"공격에 맞은 몬스터의 이동 속도가 {Percent(ItemEffects.SlowFraction(level))} 느려진다({Number(ItemEffects.SlowDurationSeconds)}초, 맞을 때마다 갱신).",
        ItemKind.TimeStop =>
            $"{Number(ItemEffects.TimeStopCooldownSeconds)}초마다 자동으로 시간이 {Number(ItemEffects.TimeStopDurationSeconds(level))}초 멈춘다. 굳은 몬스터는 움직이지도 접촉 피해를 주지도 못한다.",
        ItemKind.Missile =>
            $"{Number(ItemEffects.MissileCooldownSeconds)}초마다 유도 미사일 {ItemEffects.MissileCount(level)}발이 나가 가까운 몬스터를 쫓아가 터진다(피해 {Number(ItemEffects.MissileDamage)}, 범위 {Number(ItemEffects.MissileSplashRadius)}m).",
        ItemKind.HitSpeed =>
            $"피해를 받으면 {Number(ItemEffects.HitSpeedDurationSeconds)}초간 이동 속도가 {Percent(ItemEffects.HitSpeedBonus(level))} 오른다.",
        ItemKind.HitInvulnerability =>
            $"몬스터에게 맞은 뒤 다음 접촉 피해까지의 무적 시간이 {Number(ItemEffects.HitInvulnerabilityBonusSeconds(level))}초 늘어난다.",
        ItemKind.Discernment =>
            $"받지 않을 때마다 좋은 아이템 확률이 오른다(희귀 +{Percent(ItemEffects.DiscernmentLuck(level, 1))}, 영웅 +{Percent(ItemEffects.DiscernmentLuck(level, 1) * 2.0)}, 전설 +{Percent(ItemEffects.DiscernmentLuck(level, 1) * 3.0)}, 최대 {ItemEffects.DiscernmentMaxDeclines}번).",
        ItemKind.ShotgunBulletSpeed =>
            $"산탄총 전용 — 탄(펠릿·지뢰)이 {Percent(ItemEffects.BulletSpeedBonusPerLevel * level)} 더 빨리 날아간다.",
        ItemKind.ShotgunMagazine =>
            $"산탄총 전용 — 탄창이 {ItemEffects.MagazineBonus(level)}발 커진다(그만큼 바로 채워진다).",
        ItemKind.ShotgunPellets =>
            $"산탄총 전용 — 한 번에 나가는 산탄이 {ItemEffects.PelletBonus(level)}개 늘어난다(개당 피해는 그대로).",
        ItemKind.ShotgunSpread =>
            $"산탄총 전용 — 산탄이 {Percent(1.0 - ItemEffects.SpreadMultiplier(level))} 덜 퍼진다.",
        ItemKind.ShotgunReloadSpeed =>
            $"산탄총 전용 — 재장전하는 동안 이동 속도가 {Percent(ItemEffects.ReloadSpeedBonus(level))} 오른다.",
        _ => "",
    };

    /// <summary>쌓인 상태가 있는 아이템의 현재 상태 한 줄 — 그런 아이템이 아니면 빈 문자열.</summary>
    public static string StateOf(ItemKind item, PlayerItems items) => item switch
    {
        ItemKind.Discernment =>
            $"받지 않은 횟수 {items.DeclineCount}/{ItemEffects.DiscernmentMaxDeclines}" + (items.DeclineCount >= ItemEffects.DiscernmentMaxDeclines ? " (최대)" : ""),
        _ => "",
    };

    private static string Percent(double fraction) =>
        (fraction * 100.0).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    private static string Number(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
