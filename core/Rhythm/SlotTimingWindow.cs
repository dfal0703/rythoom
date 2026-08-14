namespace Rythoom.Core.Rhythm;

public enum InputGrade
{
    Miss,
    Great,
    Perfect,
}

/// <summary>
/// 눈금(정박/엇박)에서 벗어난 정도(초)에 따른 판정 등급 산출.
///
/// 2026-08-14 재수정: "good를 없애자. 쓸데없는거 같아. miss 비율은 그대로 perfect,
/// great, miss로만 운영하자" — Good 등급을 없애고 Perfect/Great/Miss 3단계로
/// 줄였다. Miss 판정 경계(예전 GoodToleranceSeconds)는 그대로 유지하되, 그
/// 경계 안쪽(예전엔 Good이었던 범위)이 이제 전부 Great로 흡수된다 — 즉 Miss가
/// 나오는 기준 자체는 하나도 안 바뀌었고, 등급 이름/개수만 줄었다.
/// </summary>
public readonly struct SlotTimingWindow
{
    public double PerfectToleranceSeconds { get; }
    public double GreatToleranceSeconds { get; }

    public SlotTimingWindow(double perfectToleranceSeconds, double greatToleranceSeconds)
    {
        PerfectToleranceSeconds = perfectToleranceSeconds;
        GreatToleranceSeconds = greatToleranceSeconds;
    }

    /// <summary>
    /// 곡 BPM에 비례하는 판정창을 만든다. 입력은 항상 가장 가까운 눈금 하나에
    /// 반올림으로 배정되므로(호출부의 슬롯 배정 로직), 배정된 눈금에서 실제로
    /// 벌어질 수 있는 오차는 최대 눈금 간격의 절반(secondsPerBeat / (2 * tickCount))을
    /// 못 넘는다 — 이걸 "도달 가능한 최대 오차"로 보고, 각 등급 허용치를 그 값의
    /// 비율(0~1)로 정의한다. 비율이 1을 넘지만 않으면 어떤 BPM에서도(원소 BPM이
    /// 늘어나도) Great 판정창이 이 상한을 넘어 "Miss가 원천적으로 안 나오는" 상태가
    /// 될 수 없다 — 고정 ms였을 때 실제로 겪은 문제(BPM 50에서 Good 90ms가 최대
    /// 도달 가능 오차 75ms를 넘어버려 Miss 불가능해졌던 것)의 재발을 구조적으로 막음.
    /// </summary>
    public static SlotTimingWindow FromBeatRatios(
        double secondsPerBeat,
        int tickCount,
        double perfectRatio,
        double greatRatio)
    {
        double maxReachableOffsetSeconds = secondsPerBeat / (2.0 * tickCount);
        return new SlotTimingWindow(
            maxReachableOffsetSeconds * perfectRatio,
            maxReachableOffsetSeconds * greatRatio);
    }

    public InputGrade Grade(double offsetSeconds)
    {
        double abs = System.Math.Abs(offsetSeconds);
        if (abs <= PerfectToleranceSeconds) return InputGrade.Perfect;
        if (abs <= GreatToleranceSeconds) return InputGrade.Great;
        return InputGrade.Miss;
    }
}
