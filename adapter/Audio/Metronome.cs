using System;
using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Audio;

/// <summary>
/// 로비에서 리듬을 귀로 익히게 해주는 메트로놈. RhythmRing 꼭짓점(정박)마다 짧은 클릭을 내고,
/// 링 한 바퀴의 첫 박만 높은 음으로 강조한다. 클릭 소리는 코드로 합성해서 별도 오디오 파일이
/// 필요 없다. 출력 지연(GetOutputLatency + 다음 믹스까지의 시간 + 실측 장치 지연)만큼 미리 재생해
/// 화면의 박과 맞춘다.
/// 일시정지 중에는 노드가 멈추므로 클릭도 멈춘다.
/// </summary>
public partial class Metronome : Node
{
    private const int TicksPerCycle = 4;
    private const int SampleRate = 44100;
    private const string BusName = "SFX_UI";

    /// <summary>Godot가 보고하는 출력 지연(GetOutputLatency, 기본 10ms)에 더해지는 실제 장치 지연 —
    /// WASAPI 공유 모드에서 루프백 녹음으로 측정한 값(클릭이 박보다 약 45ms 늦게 들렸다).</summary>
    private const double DeviceExtraLatencySeconds = 0.040;

    private Conductor _conductor = null!;
    private AudioStreamPlayer _accent = null!;
    private AudioStreamPlayer _tick = null!;
    private long _lastTick = -1;

    public override void _Ready()
    {
        _conductor = GetNode<Conductor>("/root/Conductor");
        _accent = CreatePlayer(CreateClick(1500.0));
        _tick = CreatePlayer(CreateClick(1000.0));
    }

    public override void _Process(double delta)
    {
        if (!_conductor.IsPlaying)
        {
            _lastTick = -1;
            return;
        }

        double playDelay = AudioServer.GetOutputLatency() + AudioServer.GetTimeToNextMix() + DeviceExtraLatencySeconds;
        double position = _conductor.LiveSongPositionSeconds + playDelay;
        long tick = (long)Math.Floor(position / (_conductor.SecondsPerBeat / TicksPerCycle));
        if (tick == _lastTick)
            return;

        _lastTick = tick;
        (tick % TicksPerCycle == 0 ? _accent : _tick).Play();
    }

    private AudioStreamPlayer CreatePlayer(AudioStream stream)
    {
        var player = new AudioStreamPlayer { Stream = stream, Bus = BusName };
        AddChild(player);
        return player;
    }

    /// <summary>나무 블록 같은 짧은 클릭 — 기본음 + 배음에 빠른 감쇠(약 40ms)를 준 16비트 모노 PCM.</summary>
    private static AudioStreamWav CreateClick(double frequency)
    {
        int count = (int)(SampleRate * 0.04);
        var data = new byte[count * 2];
        for (int i = 0; i < count; i++)
        {
            double t = (double)i / SampleRate;
            double envelope = Math.Exp(-t / 0.007);
            double sample = (Math.Sin(2 * Math.PI * frequency * t) + 0.4 * Math.Sin(2 * Math.PI * frequency * 2.0 * t)) * envelope * 0.45;
            short value = (short)Math.Clamp(sample * short.MaxValue, short.MinValue, short.MaxValue);
            data[i * 2] = (byte)(value & 0xFF);
            data[i * 2 + 1] = (byte)((value >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SampleRate,
            Stereo = false,
            Data = data,
        };
    }
}
