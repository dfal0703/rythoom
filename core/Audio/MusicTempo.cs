namespace Rythoom.Core.Audio;

/// <summary>
/// 곡의 원래 템포(SourceBpm)를 무기 BPM에 맞출 때의 계산. 타임스트레치 배율이 1에서
/// 멀어질수록 음질이 나빠지므로 허용 범위를 넘으면 늘리지 않고 원속도로 둔다.
/// </summary>
public static class MusicTempo
{
    public const double MinStretchRatio = 0.75;
    public const double MaxStretchRatio = 1.34;

    /// <summary>목표 BPM / 원래 BPM. 입력이 유효하지 않으면 1(원속도).</summary>
    public static double StretchRatio(double targetBpm, double sourceBpm)
    {
        if (targetBpm <= 0.0 || sourceBpm <= 0.0)
            return 1.0;
        return targetBpm / sourceBpm;
    }

    public static bool IsStretchAcceptable(double ratio) =>
        ratio >= MinStretchRatio && ratio <= MaxStretchRatio;

    /// <summary>한 마디의 길이(초) — 4/4 기준.</summary>
    public static double MeasureSeconds(double bpm, int beatsPerMeasure = 4) =>
        bpm <= 0.0 ? 0.0 : 60.0 / bpm * beatsPerMeasure;
}
