using System.Globalization;

namespace Rythoom.Core.Items;

/// <summary>아이템의 표시 이름/한 글자 기호(HUD 아이콘용)/단계별 효과 문구. 문구의 숫자는 ItemEffects에서 읽는다.</summary>
public static class ItemDescriptions
{
    public static string NameOf(ItemKind item) => item switch
    {
        ItemKind.Poison => "독",
        ItemKind.Lifesteal => "흡혈",
        ItemKind.Knockback => "밀치기",
        ItemKind.Shield => "보호막",
        ItemKind.Execute => "처형",
        ItemKind.Thorns => "가시",
        ItemKind.Revive => "부활",
        ItemKind.Slow => "슬로우",
        ItemKind.TimeStop => "시간 정지",
        ItemKind.Missile => "유도 미사일",
        ItemKind.HitSpeed => "질주",
        ItemKind.HitInvulnerability => "무적 시간",
        ItemKind.ShotgunBulletSpeed => "고속탄",
        ItemKind.ShotgunMagazine => "확장 탄창",
        ItemKind.ShotgunPellets => "산탄 증량",
        ItemKind.ShotgunSpread => "집속 총열",
        ItemKind.ShotgunReloadSpeed => "재장전 질주",
        _ => item.ToString(),
    };

    /// <summary>HUD 아이콘 칸 안에 쓰는 한 글자.</summary>
    public static string GlyphOf(ItemKind item) => item switch
    {
        ItemKind.Poison => "독",
        ItemKind.Lifesteal => "혈",
        ItemKind.Knockback => "밀",
        ItemKind.Shield => "막",
        ItemKind.Execute => "처",
        ItemKind.Thorns => "가",
        ItemKind.Revive => "활",
        ItemKind.Slow => "슬",
        ItemKind.TimeStop => "정",
        ItemKind.Missile => "미",
        ItemKind.HitSpeed => "질",
        ItemKind.HitInvulnerability => "무",
        ItemKind.ShotgunBulletSpeed => "고",
        ItemKind.ShotgunMagazine => "창",
        ItemKind.ShotgunPellets => "증",
        ItemKind.ShotgunSpread => "집",
        ItemKind.ShotgunReloadSpeed => "재",
        _ => "?",
    };

    /// <summary>알림 한 줄에 들어가는 짧은 요약 — 단계별 수치가 들어간 전체 설명은 Describe(F1 가이드).</summary>
    public static string SummaryOf(ItemKind item) => item switch
    {
        ItemKind.Poison => "모든 공격에 독 부여",
        ItemKind.Lifesteal => "공격으로 체력 회복",
        ItemKind.Knockback => "맞은 몬스터를 뒤로 밀침",
        ItemKind.Shield => "주기적으로 보호막 생성",
        ItemKind.Execute => "체력이 낮은 몬스터 즉사",
        ItemKind.Thorns => "접촉 피해를 되돌려줌",
        ItemKind.Revive => "죽으면 부활",
        ItemKind.Slow => "맞은 몬스터가 느려짐",
        ItemKind.TimeStop => "주기적으로 시간 정지",
        ItemKind.Missile => "주기적으로 유도 미사일 발사",
        ItemKind.HitSpeed => "맞으면 이동 속도 증가",
        ItemKind.HitInvulnerability => "맞은 뒤 무적 시간 증가",
        ItemKind.ShotgunBulletSpeed => "산탄총 탄속 증가",
        ItemKind.ShotgunMagazine => "산탄총 탄창 증가",
        ItemKind.ShotgunPellets => "산탄 발사 개수 증가",
        ItemKind.ShotgunSpread => "산탄 퍼짐 감소",
        ItemKind.ShotgunReloadSpeed => "재장전 중 이동 속도 증가",
        _ => "",
    };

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

    private static string Percent(double fraction) =>
        (fraction * 100.0).ToString("0.#", CultureInfo.InvariantCulture) + "%";

    private static string Number(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
}
