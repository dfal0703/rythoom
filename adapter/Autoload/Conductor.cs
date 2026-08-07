using Godot;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// Autoload 싱글톤. Godot 오디오 시계를 읽어 ConductorCore(순수 로직)에 넘기고,
/// 새 비트에 진입할 때마다 BeatHit 시그널을 쏜다. _Process(delta) 누적 방식은
/// 드리프트가 생기므로 절대 쓰지 않고, 매 프레임 AudioServer 기준 재생 위치를 새로 읽는다.
/// </summary>
public partial class Conductor : Node
{
    [Signal]
    public delegate void BeatHitEventHandler(long beatIndex);

    [Export] public AudioStreamPlayer? MusicPlayer;
    [Export] public double Bpm = 60.0;

    private ConductorCore _core = null!;
    private long _lastBeatIndex = -1;
    private bool _isPlaying;

    public double SongPositionSeconds { get; private set; }

    public override void _Ready()
    {
        _core = new ConductorCore(Bpm);
    }

    /// <summary>곡 시작. 다른 BPM으로 바꾸려면 SetBpm을 먼저 호출.</summary>
    public void Play()
    {
        if (MusicPlayer is null)
        {
            GD.PushError("Conductor.MusicPlayer가 설정되지 않았습니다.");
            return;
        }
        _lastBeatIndex = -1;
        MusicPlayer.Play();
        _isPlaying = true;
    }

    public void Stop()
    {
        MusicPlayer?.Stop();
        _isPlaying = false;
    }

    public void SetBpm(double bpm)
    {
        Bpm = bpm;
        _core.SetBpm(bpm);
    }

    /// <summary>현재 비트 기준 가장 가까운 비트까지의 오차(초). 판정 로직에서 사용.</summary>
    public double GetOffsetFromNearestBeat() => _core.GetOffsetFromNearestBeat(SongPositionSeconds);

    public double SecondsPerBeat => _core.SecondsPerBeat;

    /// <summary>현재 비트 내 위상 (0~1, 0 = 정박) — RhythmRing 마커 애니메이션에 사용.</summary>
    public double GetBeatPhase() => _core.GetBeatPhase(SongPositionSeconds);

    public override void _PhysicsProcess(double delta)
    {
        if (!_isPlaying || MusicPlayer is null)
            return;

        SongPositionSeconds = MusicPlayer.GetPlaybackPosition()
            + AudioServer.GetTimeSinceLastMix()
            - AudioServer.GetOutputLatency();

        long beatIndex = _core.GetNearestBeatIndex(SongPositionSeconds);
        if (beatIndex != _lastBeatIndex)
        {
            _lastBeatIndex = beatIndex;
            EmitSignal(SignalName.BeatHit, beatIndex);
        }
    }
}
