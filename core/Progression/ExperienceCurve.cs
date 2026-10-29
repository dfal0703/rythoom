using System;

namespace Rythoom.Core.Progression;

/// <summary>
/// 레벨별 필요 경험치. 레벨 L에서 L+1로 올라가는 데 BaseRequirement에, 레벨이 오른 횟수 n(= L-1)에 비례하는
/// 선형 항과 n²에 비례하는 이차 항을 더한 만큼 필요하다 — 레벨이 오를수록 눈에 띄게 가팔라진다.
/// 누적 경험치는 대략 5레벨 50, 10레벨 260, 15레벨 770, 20레벨 1700이다. Godot에 의존하지 않는다.
/// </summary>
public static class ExperienceCurve
{
    public const double BaseRequirement = 6.0;
    public const double LinearGrowthPerLevel = 3.0;
    public const double QuadraticGrowthPerLevel = 0.5;

    /// <summary>level에서 level+1로 올라가는 데 필요한 경험치 — 1 미만의 레벨은 1로 본다.</summary>
    public static double RequiredToAdvance(int level)
    {
        int n = Math.Max(level, 1) - 1;
        return BaseRequirement + LinearGrowthPerLevel * n + QuadraticGrowthPerLevel * n * n;
    }
}
