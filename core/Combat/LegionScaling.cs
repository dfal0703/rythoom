namespace Rythoom.Core.Combat;

/// <summary>
/// "재앙의 군단"이 소환된 뒤 시간이 지날수록 새로 나오는 군단 몬스터가 강해지는 규칙. StepSeconds마다
/// 한 단계씩 오르고(StepOf), 단계마다 체력·접촉 피해·이동 속도가 정해진 비율로 늘어난다(Scale).
/// 이미 나온 몬스터는 바뀌지 않는다 — 스폰 시점의 단계로 정의를 만들어 쓴다. 속도는 너무 빨라지지
/// 않게 상한이 있다. Godot에 의존하지 않는다.
/// </summary>
public static class LegionScaling
{
    public const double StepSeconds = 60.0;
    public const double HealthPerStep = 0.12;
    public const double ContactDamagePerStep = 0.08;
    public const double MoveSpeedPerStep = 0.015;
    public const double MaxMoveSpeedBonus = 0.3;

    /// <summary>소환 후 seconds초가 지났을 때의 강화 단계(0부터).</summary>
    public static int StepOf(double secondsSinceSummon) =>
        secondsSinceSummon <= 0.0 ? 0 : (int)(secondsSinceSummon / StepSeconds);

    /// <summary>단계 step만큼 강해진 정의 — 0단계면 그대로다.</summary>
    public static EnemyDefinition Scale(EnemyDefinition definition, int step)
    {
        if (step <= 0)
            return definition;

        return definition with
        {
            MaxHealth = definition.MaxHealth * (1.0 + HealthPerStep * step),
            ContactDamage = definition.ContactDamage * (1.0 + ContactDamagePerStep * step),
            MoveSpeed = definition.MoveSpeed * (1.0 + System.Math.Min(MaxMoveSpeedBonus, MoveSpeedPerStep * step)),
        };
    }
}
