namespace Rythoom.Core.Rhythm;

public enum InputGrade
{
    Miss,
    Good,
    Great,
    Perfect,
}

/// <summary>
/// 눈금(정박/엇박)에서 벗어난 정도(초)에 따른 판정 등급 산출. 고정 ms 허용 오차 —
/// RhythmRing의 8눈금(0, 0.5, 1, ... 3.5)은 BPM과 무관하게 화면상 같은 간격으로
/// 돌므로, 곡 BPM 비례가 아니라 고정 시간 오차로 판정한다.
/// </summary>
public readonly struct SlotTimingWindow
{
    public double PerfectToleranceSeconds { get; }
    public double GreatToleranceSeconds { get; }
    public double GoodToleranceSeconds { get; }

    public SlotTimingWindow(double perfectToleranceSeconds, double greatToleranceSeconds, double goodToleranceSeconds)
    {
        PerfectToleranceSeconds = perfectToleranceSeconds;
        GreatToleranceSeconds = greatToleranceSeconds;
        GoodToleranceSeconds = goodToleranceSeconds;
    }

    public InputGrade Grade(double offsetSeconds)
    {
        double abs = System.Math.Abs(offsetSeconds);
        if (abs <= PerfectToleranceSeconds) return InputGrade.Perfect;
        if (abs <= GreatToleranceSeconds) return InputGrade.Great;
        if (abs <= GoodToleranceSeconds) return InputGrade.Good;
        return InputGrade.Miss;
    }
}
