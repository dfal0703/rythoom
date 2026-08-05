namespace Rythoom.Core.Combat;

/// <summary>
/// 데미지 계산 스켈레톤. 기획서에 밸런스 수치(계수, 크리티컬 등)가 아직 없어
/// 단일/조합 공격의 기본 골격만 잡아둔다 — 실제 수치는 추후 기획 확정 후 채움.
/// </summary>
public static class DamageCalculator
{
    public static double SingleElementDamage(ElementDefinition element)
    {
        return element.BaseDamage;
    }

    /// <summary>두 원소를 동시 사용할 때의 기본 피해 (조합 스킬 발동 이전, 단순 병타 시).</summary>
    public static double DualElementDamage(ElementDefinition left, ElementDefinition right)
    {
        return left.BaseDamage + right.BaseDamage;
    }
}
