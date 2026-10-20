namespace Rythoom.Core.Audio;

/// <summary>
/// 곡이 끝에 닿을 때마다 되감아야 하는 시점을 알려준다. 리듬 시계가 기준이라 시작 시각이
/// 아니라 "곡 시작 후 경과 초"만 받는다. 곡은 처음부터 firstWrapSeconds까지 한 번 재생되고,
/// 그 뒤로는 반복 구간(주기 loopSeconds)이 계속 돈다 — 인트로가 없으면 두 값이 같다.
/// 한 바퀴가 끝나기 lookahead초 전에 한 번씩 true를 돌려주고, 같은 시점에서 다시 true를
/// 돌려주지 않는다.
/// </summary>
public sealed class LoopSchedule
{
    private readonly double _firstWrapSeconds;
    private int _nextWrap = 1;

    /// <summary>반복 구간 하나의 길이(초).</summary>
    public double LoopSeconds { get; }

    /// <summary>지금까지 되감기를 알린 횟수.</summary>
    public int StartedLoops => _nextWrap - 1;

    public LoopSchedule(double loopSeconds)
        : this(loopSeconds, loopSeconds)
    {
    }

    public LoopSchedule(double firstWrapSeconds, double loopSeconds)
    {
        _firstWrapSeconds = firstWrapSeconds;
        LoopSeconds = loopSeconds;
    }

    public void Reset() => _nextWrap = 1;

    /// <summary>다음 되감기를 지금 시작해야 하면 true. elapsedSeconds는 곡 시작(리듬 시계 0)
    /// 이후 경과 시간이고, idealWrapSeconds는 그 되감기가 일어나야 하는 정확한 시각이다.</summary>
    public bool ShouldWrap(double elapsedSeconds, double lookaheadSeconds, out double idealWrapSeconds)
    {
        idealWrapSeconds = _firstWrapSeconds + (_nextWrap - 1) * LoopSeconds;
        if (LoopSeconds <= 0.0 || _firstWrapSeconds <= 0.0 || elapsedSeconds < idealWrapSeconds - lookaheadSeconds)
            return false;

        _nextWrap++;
        return true;
    }
}
