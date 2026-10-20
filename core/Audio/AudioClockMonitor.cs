namespace Rythoom.Core.Audio;

/// <summary>
/// 리듬 시계(Conductor)와 오디오 재생 위치 사이의 어긋남을 추적한다. 시작 직후 첫
/// 샘플로 기준 오프셋(장치 버퍼 지연 등 상수 성분)을 잡고, 이후 그 기준에서 벌어진
/// 양(드리프트)만 보고한다 — 상수 오프셋은 보정 대상이고 드리프트는 감시 대상이다.
/// </summary>
public sealed class AudioClockMonitor
{
    private bool _calibrated;

    /// <summary>보정 시점의 (오디오 위치 - 리듬 시계). 양수면 오디오가 앞서 있다.</summary>
    public double OffsetSeconds { get; private set; }

    /// <summary>기준 오프셋을 뺀 현재 어긋남(초). 양수면 오디오가 리듬 시계보다 앞선다.</summary>
    public double DriftSeconds { get; private set; }

    public double MaxAbsDriftSeconds { get; private set; }

    public bool IsCalibrated => _calibrated;

    public void Reset()
    {
        _calibrated = false;
        OffsetSeconds = 0.0;
        DriftSeconds = 0.0;
        MaxAbsDriftSeconds = 0.0;
    }

    /// <summary>두 시계의 현재 값을 넣고 드리프트를 돌려준다. 첫 호출이 기준이 된다.</summary>
    public double Update(double conductorSeconds, double audioSeconds)
    {
        double raw = audioSeconds - conductorSeconds;
        if (!_calibrated)
        {
            _calibrated = true;
            OffsetSeconds = raw;
        }

        DriftSeconds = raw - OffsetSeconds;
        double abs = DriftSeconds < 0.0 ? -DriftSeconds : DriftSeconds;
        if (abs > MaxAbsDriftSeconds)
            MaxAbsDriftSeconds = abs;
        return DriftSeconds;
    }
}
