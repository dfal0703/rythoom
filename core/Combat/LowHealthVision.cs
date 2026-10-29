using System;

namespace Rythoom.Core.Combat;

/// <summary>
/// 체력이 적어질수록 시야가 흐려지는 정도. 체력 비율이 StartRatio 아래로 내려가면 흐려지기 시작해 FullRatio에서 가장
/// 흐려진다(0~1) — 그 사이는 부드럽게 이어진다. LowHealthBlur가 이 값으로 화면 흐림/붉은 테두리를 정한다.
/// Godot에 의존하지 않는다.
/// </summary>
public static class LowHealthVision
{
    public const double StartRatio = 0.25;
    public const double FullRatio = 0.1;

    /// <summary>healthRatio(현재 체력 / 최대 체력)에서의 흐림 세기(0 = 선명, 1 = 가장 흐림).</summary>
    public static double Intensity(double healthRatio)
    {
        double t = Math.Clamp((StartRatio - healthRatio) / (StartRatio - FullRatio), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }
}
