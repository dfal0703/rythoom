using System;
using System.Collections.Generic;

namespace Rythoom.Core.Audio;

/// <summary>비트 감지 결과를 박 격자(BPM, 첫 박, 규칙성)로 요약한 리포트.</summary>
/// <param name="BeatCount">분석에 쓴 박 개수.</param>
/// <param name="Bpm">격자 간격에서 구한 BPM.</param>
/// <param name="FirstBeatSeconds">격자로 보정한 첫 박 위치(초). 0에 가까워야 곡이 첫 박부터 시작한 것이다.</param>
/// <param name="MaxDeviationSeconds">격자에서 가장 멀리 벗어난 박의 오차(초) — 작을수록 템포가 일정하다.</param>
public sealed record BeatGridReport(int BeatCount, double Bpm, double FirstBeatSeconds, double MaxDeviationSeconds);

/// <summary>
/// 비트 감지(Project DJ의 Beat This)가 돌려준 박 시각(초)에서 "이 곡이 정말 이 BPM으로
/// 첫 박부터 시작하는가"를 확인한다. 박이 한두 개 빠져도 간격 중앙값으로 번호를 매겨
/// 격자에 맞춘다. 마디 첫 박(다운비트) 감지는 느린 템포에서 흔들리므로 쓰지 않는다.
/// </summary>
public static class BeatGridAnalysis
{
    public const int MinimumBeats = 4;

    public static BeatGridReport? Analyze(IReadOnlyList<double> beats)
    {
        if (beats.Count < MinimumBeats)
            return null;

        var gaps = new List<double>(beats.Count - 1);
        for (int i = 1; i < beats.Count; i++)
            gaps.Add(beats[i] - beats[i - 1]);
        gaps.Sort();
        double medianGap = gaps[gaps.Count / 2];
        if (medianGap <= 0.0)
            return null;

        // 박 번호(정수)를 중앙값 간격으로 매기고, 번호 대 시각을 직선으로 맞춘다.
        int n = beats.Count;
        var index = new double[n];
        double sumX = 0, sumY = 0, sumXX = 0, sumXY = 0;
        for (int i = 0; i < n; i++)
        {
            index[i] = Math.Round((beats[i] - beats[0]) / medianGap);
            sumX += index[i];
            sumY += beats[i];
            sumXX += index[i] * index[i];
            sumXY += index[i] * beats[i];
        }

        double denominator = n * sumXX - sumX * sumX;
        if (Math.Abs(denominator) < 1e-12)
            return null;

        double slope = (n * sumXY - sumX * sumY) / denominator;
        double intercept = (sumY - slope * sumX) / n;
        if (slope <= 0.0)
            return null;

        double maxDeviation = 0.0;
        for (int i = 0; i < n; i++)
            maxDeviation = Math.Max(maxDeviation, Math.Abs(beats[i] - (intercept + slope * index[i])));

        return new BeatGridReport(n, 60.0 / slope, intercept, maxDeviation);
    }
}
