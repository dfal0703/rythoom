namespace Rythoom.Core.Audio;

/// <summary>
/// 곡을 같은 길이로 반복 재생할 때, 다음 바퀴를 시작해야 하는 시점을 알려준다. 리듬
/// 시계가 기준이라 시작 시각이 아니라 "곡 시작 후 경과 초"만 받는다 — 한 바퀴가
/// 끝나기 lookahead초 전에 한 번씩 true를 돌려주고, 같은 바퀴에서 다시 true를
/// 돌려주지 않는다.
/// </summary>
public sealed class LoopSchedule
{
    private int _nextLoop = 1;

    public double LoopSeconds { get; }

    /// <summary>지금까지 시작을 알린 바퀴 수(첫 바퀴 포함 전에는 0).</summary>
    public int StartedLoops => _nextLoop - 1;

    public LoopSchedule(double loopSeconds)
    {
        LoopSeconds = loopSeconds;
    }

    public void Reset() => _nextLoop = 1;

    /// <summary>다음 바퀴를 지금 시작해야 하면 true. elapsedSeconds는 곡 시작(리듬 시계
    /// 0) 이후 경과 시간이다.</summary>
    public bool ShouldStartNextLoop(double elapsedSeconds, double lookaheadSeconds, out double idealStartSeconds)
    {
        idealStartSeconds = _nextLoop * LoopSeconds;
        if (LoopSeconds <= 0.0 || elapsedSeconds < idealStartSeconds - lookaheadSeconds)
            return false;

        _nextLoop++;
        return true;
    }
}
