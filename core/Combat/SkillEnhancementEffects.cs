namespace Rythoom.Core.Combat;

/// <summary>충격탄 "블랙홀" 강화의 수치 — DurationSeconds 동안 Radius 안의 몬스터를 PullSpeed(m/s)로
/// 중심으로 끌어당기며 TickIntervalSeconds마다 지속 피해를 준다(한 틱의 피해는 산탄 한 번 분량 ×
/// TickBlastMultiplier). CollapseRadius가 0보다 크면 사라지는 순간 그 반경 안에 폭발이 일어나고,
/// 피해는 산탄 한 번 분량(산탄 강화 배율 포함)의 CollapseBlastMultiplier배다.</summary>
public readonly record struct BlackHoleSpec(
    double DurationSeconds,
    double Radius,
    double PullSpeed,
    double TickIntervalSeconds,
    double TickBlastMultiplier,
    double CollapseRadius,
    double CollapseBlastMultiplier);

/// <summary>
/// 스킬 강화 횟수(SkillEnhancements.LevelOf)별로 달라지는 스킬 수치. 강화 효과의 숫자는 전부 여기
/// 한 곳에 두고 Adapter(SkillCaster 등)가 레벨을 넘겨 읽는다 — 설명 문구(SkillDescriptions)도
/// 같은 값을 참조해서 문구와 실제 수치가 어긋나지 않는다. 산탄 강화의 강화 효과는
/// DamageCalculator.ShotgunBoostMaxTier에 있다. Godot에 의존하지 않는다.
/// </summary>
public static class SkillEnhancementEffects
{
    // 지뢰탄 — 1강: 폭발 범위 확대, 2강: 여진(터진 자리에서 조금 뒤 더 큰 폭발이 한 번 더).
    public const double MineBaseExplosionRadius = 1.5;
    public const double MineEnlargedExplosionRadius = 2.6;
    public const double MineAftershockDelaySeconds = 0.5;
    public const double MineAftershockDamageMultiplier = 0.8;
    public const double MineAftershockRadiusMultiplier = 1.5;

    public static double MineExplosionRadius(int level) =>
        level >= 1 ? MineEnlargedExplosionRadius : MineBaseExplosionRadius;

    /// <summary>여진 폭발의 피해 배율(첫 폭발 대비) — 0이면 여진 없음.</summary>
    public static double MineAftershockDamage(int level) => level >= 2 ? MineAftershockDamageMultiplier : 0.0;

    // 산탄 난사 — 1강: 연사 간격 단축, 2강: 과열 재장전 페널티 제거.
    public const double SprayBaseIntervalSeconds = 0.15;
    public const double SprayFastIntervalSeconds = 0.10;
    public const double SprayBaseOverheatReloadMultiplier = 2.0;

    public static double SprayIntervalSeconds(int level) =>
        level >= 1 ? SprayFastIntervalSeconds : SprayBaseIntervalSeconds;

    /// <summary>난사가 끝난 뒤 재장전 시간 배율 — 1이면 과열 없이 평소 속도.</summary>
    public static double SprayOverheatReloadMultiplier(int level) =>
        level >= 2 ? 1.0 : SprayBaseOverheatReloadMultiplier;

    // 충격탄 — 1강: 블랙홀, 2강: 더 오래 유지 + 사라질 때 붕괴 폭발.
    public const double BlackHoleRadius = 7.0;
    public const double BlackHolePullSpeed = 10.0;
    public const double BlackHoleDurationSeconds = 2.5;
    public const double BlackHoleCollapsingDurationSeconds = 4.0;
    public const double BlackHoleCollapseRadius = 4.0;
    public const double BlackHoleCollapseBlastMultiplier = 1.0;

    /// <summary>블랙홀 지속 피해 — 반경 안 몬스터에게 이 간격마다 산탄 한 번 분량의 TickBlastMultiplier배를
    /// 준다(초당 0.4번 분량).</summary>
    public const double BlackHoleTickIntervalSeconds = 0.25;
    public const double BlackHoleTickBlastMultiplier = 0.1;

    /// <summary>충격탄이 남기는 블랙홀 — 강화하지 않았으면(0강) null.</summary>
    public static BlackHoleSpec? ImpactBlackHole(int level) => level switch
    {
        <= 0 => null,
        1 => new BlackHoleSpec(BlackHoleDurationSeconds, BlackHoleRadius, BlackHolePullSpeed,
            BlackHoleTickIntervalSeconds, BlackHoleTickBlastMultiplier, 0.0, 0.0),
        _ => new BlackHoleSpec(BlackHoleCollapsingDurationSeconds, BlackHoleRadius, BlackHolePullSpeed,
            BlackHoleTickIntervalSeconds, BlackHoleTickBlastMultiplier,
            BlackHoleCollapseRadius, BlackHoleCollapseBlastMultiplier),
    };
}
