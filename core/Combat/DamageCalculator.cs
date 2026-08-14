using Rythoom.Core.Rhythm;

namespace Rythoom.Core.Combat;

/// <summary>
/// 데미지 계산 스켈레톤. 기획서에 밸런스 수치(계수, 크리티컬 등)가 아직 없어
/// 단일/조합 공격의 기본 골격만 잡아둔다 — 실제 수치는 추후 기획 확정 후 채움.
/// </summary>
public static class DamageCalculator
{
    /// <summary>두 원소를 동시 사용할 때의 기본 피해 (조합 스킬 발동 이전, 단순 병타 시).
    /// 콤보 스킬(fire_tornado 등)이 그대로 쓰는 계산이라 남겨둔다 — 평타(단일 원소)
    /// 쪽은 무기 시스템(WeaponPelletDamage 등)으로 대체됐다.</summary>
    public static double DualElementDamage(ElementDefinition left, ElementDefinition right)
    {
        return left.BaseDamage + right.BaseDamage;
    }

    /// <summary>판정 등급에 따른 데미지 배율 — 2026-08-14 사용자 요청으로 "판정에
    /// 상관없이 아무때나 눌러도 발사"하도록 바뀌면서, 예전처럼 Miss면 아예 발사를
    /// 막는 대신 이 배율로 약하게나마 항상 맞게 했다. 판정에 가까울수록(Perfect에
    /// 가까울수록) 배율이 높아진다 — 리듬 정확도가 여전히 의미 있게 남도록.
    /// Good 등급은 폐지되어(2026-08-14 재수정: "good를 없애자") Great로 흡수됐다.</summary>
    public static double GradeDamageMultiplier(InputGrade grade) => grade switch
    {
        InputGrade.Perfect => 1.5,
        InputGrade.Great => 1.2,
        InputGrade.Miss => 0.5,
        _ => 1.0,
    };

    /// <summary>무기 기본 공격(좌클릭, 단일 노트) 펠릿/발 하나의 피해 — 산탄총은 이 값을
    /// PelletCount개만큼 각각 적용해 명중한 펠릿 수에 비례해 데미지가 쌓인다. grade로
    /// 판정 정확도에 따른 배율(GradeDamageMultiplier)을 곱한다.</summary>
    public static double WeaponPelletDamage(WeaponDefinition weapon, InputGrade grade) =>
        weapon.BaseDamage * GradeDamageMultiplier(grade);

    /// <summary>차지 시간(heldSeconds)에 비례해 커지는 차지 데미지 배율(2026-08-14
    /// 사용자 요청: "모든 산탄은 차지 시간에 비례해서 데미지가 강해져야 해") —
    /// 누르자마자(0초)면 1.0배(기본 공격과 비슷), fullChargeSeconds만큼 채워
    /// 누르면 weapon.ChargeDamageMultiplier(무기별 최대 배율)에 도달하고 그 이상
    /// 눌러도 거기서 멈춘다(무한정 커지는 걸 막는 상한). fullChargeSeconds가
    /// 0 이하면 항상 최대 배율(나눗셈 보호).</summary>
    public static double ChargeDamageScale(WeaponDefinition weapon, double heldSeconds, double fullChargeSeconds)
    {
        if (fullChargeSeconds <= 0.0)
            return weapon.ChargeDamageMultiplier;
        double t = System.Math.Clamp(heldSeconds / fullChargeSeconds, 0.0, 1.0);
        return 1.0 + (weapon.ChargeDamageMultiplier - 1.0) * t;
    }

    /// <summary>무기 차지 공격(우클릭, 롱노트) 펠릿/발 하나의 피해 — ChargeDamageScale로
    /// 실제로 누르고 있던 시간만큼 강해지고, 여기에도 판정 배율을 곱한다.</summary>
    public static double WeaponChargePelletDamage(WeaponDefinition weapon, InputGrade grade, double heldSeconds, double fullChargeSeconds) =>
        weapon.BaseDamage * ChargeDamageScale(weapon, heldSeconds, fullChargeSeconds) * GradeDamageMultiplier(grade);

    /// <summary>차지 공격의 펠릿/발 수 — ChargePelletCountMultiplier로 기본 공격보다
    /// 넓게/많이 퍼뜨린다(정수로 반올림, 최소 1). 펠릿 수는 판정과 무관 — 배율은
    /// 데미지에만 적용한다.</summary>
    public static int WeaponChargePelletCount(WeaponDefinition weapon) =>
        System.Math.Max(1, (int)System.Math.Round(weapon.PelletCount * weapon.ChargePelletCountMultiplier));

    /// <summary>산탄총 콤보 스킬 "산탄 강화"(shotgun_boost)의 단계별 데미지 배율 —
    /// 1단계 1.5배, 2단계 2.0배, 3단계 2.5배. 0단계(비활성)는 1.0배(영향 없음).
    /// 사용자 지정 수치(2026-08-14). SkillCaster가 매 발사 시점에 현재 단계
    /// (StackingSkillBuff.CurrentTier)를 조회해서 곱한다.</summary>
    public static double ShotgunBoostMultiplier(int tier) => tier switch
    {
        1 => 1.5,
        2 => 2.0,
        3 => 2.5,
        _ => 1.0,
    };
}
