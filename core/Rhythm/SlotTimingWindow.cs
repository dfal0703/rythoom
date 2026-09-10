namespace Rythoom.Core.Rhythm;

public enum InputGrade
{
    Miss,
    Great,
    Perfect,
}

/// <summary>
/// 눈금(정박/엇박)에서 벗어난 정도(초)에 따른 판정 등급 산출. 등급은 Perfect/Great/Miss
/// 3단계이며, PerfectToleranceSeconds/GreatToleranceSeconds 두 경계로 나뉜다.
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
    /// 비율(0~1)로 정의한다. 비율이 1을 넘지만 않으면 어떤 BPM에서도 Great 판정창이
    /// 이 상한을 넘어 "Miss가 원천적으로 안 나오는" 상태가 될 수 없다 — 고정 ms 값과
    /// 달리 BPM에 무관하게 Miss가 항상 나올 수 있도록 구조적으로 보장한다.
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
