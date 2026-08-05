namespace Rythoom.Core.Rhythm;

public enum TimingGrade
{
    Miss,
    Good,
    Perfect,
}

/// <summary>
/// 입력이 비트에서 얼마나 벗어났는지에 따른 판정 등급 산출.
/// 허용 오차는 곡 BPM에 비례하도록 초 단위 대신 "비트 대비 비율"로 받는다.
/// </summary>
public readonly struct BeatTimingWindow
{
    public double PerfectToleranceSeconds { get; }
    public double GoodToleranceSeconds { get; }

    public BeatTimingWindow(double perfectToleranceSeconds, double goodToleranceSeconds)
    {
        PerfectToleranceSeconds = perfectToleranceSeconds;
        GoodToleranceSeconds = goodToleranceSeconds;
    }

    /// <summary>BPM 기준 표준 판정 윈도우. secondsPerBeat의 일정 비율로 스케일.</summary>
    public static BeatTimingWindow ForSecondsPerBeat(double secondsPerBeat)
    {
        return new BeatTimingWindow(
            perfectToleranceSeconds: secondsPerBeat * 0.12,
            goodToleranceSeconds: secondsPerBeat * 0.25);
    }

    public TimingGrade Grade(double offsetFromBeatSeconds)
    {
        double abs = System.Math.Abs(offsetFromBeatSeconds);
        if (abs <= PerfectToleranceSeconds) return TimingGrade.Perfect;
        if (abs <= GoodToleranceSeconds) return TimingGrade.Good;
        return TimingGrade.Miss;
    }
}
