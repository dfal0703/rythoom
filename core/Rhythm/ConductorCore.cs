using System;

namespace Rythoom.Core.Rhythm;

/// <summary>
/// 순수 비트 타이밍 계산기. Godot 오디오 API를 전혀 참조하지 않는다 —
/// Adapter 레이어(예: adapter/Autoload/Conductor.cs)가 실제 재생 위치(초)를
/// 매 프레임 넘겨주면 이 클래스가 비트 번호/위상만 계산한다.
/// </summary>
public sealed class ConductorCore
{
    public double Bpm { get; private set; }
    public double SecondsPerBeat => 60.0 / Bpm;

    public ConductorCore(double bpm)
    {
        SetBpm(bpm);
    }

    public void SetBpm(double bpm)
    {
        if (bpm <= 0)
            throw new ArgumentOutOfRangeException(nameof(bpm), "BPM must be positive.");
        Bpm = bpm;
    }

    /// <summary>주어진 재생 위치(초)가 몇 번째 비트인지 (소수 포함, 0-based).</summary>
    public double GetBeatPosition(double songPositionSeconds)
    {
        return songPositionSeconds / SecondsPerBeat;
    }

    /// <summary>가장 가까운 정수 비트까지의 오차(초). 음수면 비트 이전, 양수면 비트 이후.</summary>
    public double GetOffsetFromNearestBeat(double songPositionSeconds)
    {
        double beatPos = GetBeatPosition(songPositionSeconds);
        double nearestBeat = Math.Round(beatPos);
        return (beatPos - nearestBeat) * SecondsPerBeat;
    }

    public long GetNearestBeatIndex(double songPositionSeconds)
    {
        return (long)Math.Round(GetBeatPosition(songPositionSeconds));
    }

    /// <summary>비트 내 위상 (0~1, 0 = 정박). 판정 UI에서 비트 사이클 애니메이션에 사용.</summary>
    public double GetBeatPhase(double songPositionSeconds)
    {
        double beatPos = GetBeatPosition(songPositionSeconds);
        return beatPos - Math.Floor(beatPos);
    }

    /// <summary>두 원소를 동시 장착했을 때의 실효 BPM (기획서: "두 원소의 평균").</summary>
    public static double AverageBpm(double bpmA, double bpmB) => (bpmA + bpmB) / 2.0;
}
