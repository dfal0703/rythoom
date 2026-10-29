using System;
using System.Globalization;
using System.Security.Cryptography;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Resources;
using Rythoom.Core.Audio;

namespace Rythoom.Adapter.Audio;

/// <summary>
/// 무기 음악을 Project DJ로 재생하는 Autoload. 리듬 시계는 계속 Conductor가 기준이고,
/// 이 클래스는 Conductor.Play/Stop에 맞춰 곡을 켜고 끄며 출력 지연·일시정지·루프를
/// 맞춰준다. 곡이 없거나 확장이 없으면 아무것도 하지 않아 씬 기본 MusicPlayer 경로가
/// 그대로 쓰인다. 곡은 전투 상태에서만 재생한다(로비는 Metronome만).
///
/// 맞추는 것(48kHz, 버퍼 48프레임에서 루프백 녹음으로 실측):
/// - 시작 지연: SetMusic 호출 → 첫 박이 들리기까지 약 142ms(SettingsManager.AudioOffsetMs).
///   Conductor의 0점을 그만큼 미뤄 화면의 박과 들리는 박을 맞춘다. 대기 시간은 프레임
///   delta가 아니라 절대 시각으로 센다(호출된 프레임의 delta는 호출 이전 시간이라 섞으면
///   음악이 일찍 시작된다).
/// - 루프: 곡이 한 바퀴를 끝내기 전에 CueMusic(되감기)을 미리 호출한다. Cue는 Play보다
///   약 4ms 더 걸리므로 그만큼 더 일찍 부른다. 버퍼가 클수록(480) Cue 지연이 152~194ms로
///   흔들려서 이음새 위치가 무작위가 되므로 버퍼는 작게 유지한다. 되감은 직후 Play하면 앞 구간이
///   겹쳐 들리므로 CueSettleSeconds만큼 간격을 둔다.
/// - 일시정지: Project DJ는 Godot 일시정지를 모르므로 SetMusic(false/true)로 멈추고 이어간다
///   (곡 위치 유지). 끄는 지연과 켜는 지연이 같아 어긋남이 쌓이지 않는다 — Deactivate/
///   Activate는 재개가 정지보다 약 40ms 빨라서 일시정지마다 어긋남이 쌓이므로 쓰지 않는다.
/// - 볼륨: Godot 버스를 거치지 않으므로 Master × Music 값을 VOL FX로 전달한다.
/// 개발 중에는 실행 인자 `-- --music-track=ID`로 모든 무기의 곡을 강제할 수 있다.
/// </summary>
public partial class AudioDirector : Node
{
    public const int BufferFrames = 48;

    private const string MusicResourceDir = "res://resources/music/";
    private const string SourceCacheDir = "user://pdje/src/";
    private const string RootDbPath = "user://pdje/rootdb";
    private const string SandboxPath = "user://pdje/sandbox";
    private const string TrackOverrideArg = "--music-track=";
    private const string BeatModelPath = "res://addons/Project_DJ_Godot/onnx_models/beat_this_model_final0.onnx";

    private const double CueExtraLatencySeconds = 0.004;
    private const double CueSettleSeconds = 0.12;
    private const double DeviceWarmupSeconds = 0.25;

    private PdjeBridge _bridge = null!;
    private Conductor _conductor = null!;
    private GameManager _gameManager = null!;
    private SettingsManager _settings = null!;
    private string? _overrideTrackId;

    private MusicTrackDefinition? _track;
    private string _title = "";
    private double _beatZeroSourceSeconds;
    private double _firstWrapSourceSeconds;
    private double _loopPeriodSourceSeconds;
    private long _loopStartFrames;
    private double _appliedRatio = 1.0;
    private LoopSchedule? _loop;

    private bool _running;
    private bool _musicStarted;
    private bool _pausedByUs;
    private long _pendingStartUsec;
    private double _sinceLastCueSeconds = 99.0;
    private long _musicStartFrames;
    private long _pauseStartFrames;
    private long _pausedFrames;

    public AudioClockMonitor ClockMonitor { get; } = new();

    public bool PdjeAvailable => _bridge is not null && _bridge.PlayerReady;
    public bool HasTrack => _track is not null;
    public string CurrentTrackId => _track?.Id ?? "";
    public double CurrentSourceBpm => _track?.SourceBpm ?? 0.0;
    public double LoopSeconds => _loop?.LoopSeconds ?? 0.0;
    public int LoopsStarted => _loop?.StartedLoops ?? 0;
    public bool IsMusicRunning => _running && _musicStarted;

    /// <summary>시작 이후 흐른 오디오 시간(초) — 일시정지 구간은 빠진다. 장치는 일시정지
    /// 중에도 프레임을 계속 소비하므로 그 구간을 따로 센다.</summary>
    public double AudioSeconds
    {
        get
        {
            if (!_musicStarted)
                return 0.0;
            long frames = _pausedByUs ? _pauseStartFrames : _bridge.ConsumedFrames();
            return (frames - _musicStartFrames - _pausedFrames) / (double)PdjeBridge.SampleRate;
        }
    }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;

        _conductor = GetNode<Conductor>("/root/Conductor");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _settings = GetNode<SettingsManager>("/root/SettingsManager");
        _overrideTrackId = ParseTrackOverride();

        _bridge = new PdjeBridge { Name = "PdjeBridge" };
        AddChild(_bridge);
        if (_bridge.Initialize(RootDbPath, SandboxPath) && _bridge.InitPlayer(BufferFrames))
            GD.Print("[AudioDirector] Project DJ 사용 가능");
        else
            GD.Print($"[AudioDirector] Project DJ 사용 안 함 — 씬 기본 MusicPlayer로 재생합니다. {_bridge.UnavailableReason}");

        _conductor.PlaybackStarted += OnConductorStarted;
        _conductor.PlaybackStopped += OnConductorStopped;
        _gameManager.EquippedWeaponChanged += OnWeaponChanged;
        _settings.SettingsChanged += OnSettingsChanged;

        PrepareForEquippedWeapon();
    }

    public override void _ExitTree()
    {
        _conductor.PlaybackStarted -= OnConductorStarted;
        _conductor.PlaybackStopped -= OnConductorStopped;
        _gameManager.EquippedWeaponChanged -= OnWeaponChanged;
        _settings.SettingsChanged -= OnSettingsChanged;
    }

    public override void _Process(double delta)
    {
        bool paused = GetTree().Paused;
        if (paused && !_pausedByUs && _running && _musicStarted)
        {
            _pauseStartFrames = _bridge.ConsumedFrames();
            _bridge.PauseMusic();
            _pausedByUs = true;
        }
        else if (!paused && _pausedByUs)
        {
            _pausedByUs = false;
            if (_running && _musicStarted)
            {
                _pausedFrames += _bridge.ConsumedFrames() - _pauseStartFrames;
                _bridge.ResumeMusic();
            }
        }

        if (paused)
        {
            // 시작 대기 중에 일시정지되면 대기 시각도 그만큼 미룬다(Conductor 0점이 같이 밀린다).
            if (_running && !_musicStarted)
                _pendingStartUsec += (long)(delta * 1_000_000.0);
            return;
        }

        _sinceLastCueSeconds += delta;
        if (!_running || _track is null || _loop is null)
            return;

        if (!_musicStarted)
        {
            if ((long)Time.GetTicksUsec() >= _pendingStartUsec)
                StartMusicNow();
            return;
        }

        double conductorSeconds = _conductor.LiveSongPositionSeconds;
        if (conductorSeconds > 0.0)
            ClockMonitor.Update(conductorSeconds, AudioSeconds);

        double lookahead = _settings.AudioOffsetMs / 1000.0 + CueExtraLatencySeconds;
        if (_loop.ShouldWrap(conductorSeconds, lookahead, out _))
        {
            _bridge.SeekToFrame(_loopStartFrames);
            _sinceLastCueSeconds = 0.0;
        }
    }

    /// <summary>resources/music/{trackId}.tres의 곡을 올린다. 이미 올라와 있으면 그대로 둔다.</summary>
    public bool PrepareTrack(string trackId)
    {
        if (!PdjeAvailable)
            return false;
        if (_track?.Id == trackId)
            return true;

        ReleaseTrack();

        string path = $"{MusicResourceDir}{trackId}.tres";
        var resource = ResourceLoader.Exists(path) ? ResourceLoader.Load<MusicTrackResource>(path) : null;
        if (resource?.Audio is not { } wav)
        {
            GD.PushWarning($"[AudioDirector] 곡 리소스 또는 오디오를 찾을 수 없습니다: {path}");
            return false;
        }

        if (wav.Format is not (AudioStreamWav.FormatEnum.Format8Bits or AudioStreamWav.FormatEnum.Format16Bits))
        {
            GD.PushWarning($"[AudioDirector] {trackId}: 오디오가 압축 형식입니다 — 임포트 설정의 Compress/Mode를 Disabled로 바꾸세요.");
            return false;
        }

        var track = resource.ToCore();
        string title = $"{track.Id}_{ContentTag(wav)}_{track.SourceBpm.ToString("0.####", CultureInfo.InvariantCulture).Replace('.', 'p')}";
        long registerStart = (long)Time.GetTicksMsec();
        bool registered = _bridge.IsMusicRegistered(title, track.Composer);
        if (!registered && !RegisterFromResource(wav, title, track))
            return false;
        long loadStart = (long)Time.GetTicksMsec();
        if (!_bridge.LoadMusic(title, track.Composer, track.SourceBpm))
            return false;
        long loadedAt = (long)Time.GetTicksMsec();

        _track = track;
        _title = title;
        _appliedRatio = 1.0;

        double length = wav.GetLength();
        double loopStart = Math.Clamp(track.LoopStartSeconds, 0.0, Math.Max(0.0, length - 1.0));
        _loopStartFrames = (long)Math.Round(loopStart * PdjeBridge.SampleRate);
        _loopPeriodSourceSeconds = track.LoopBars > 0
            ? track.LoopBars * MusicTempo.MeasureSeconds(track.SourceBpm)
            : length - loopStart;
        _beatZeroSourceSeconds = Math.Clamp(track.BeatZeroSeconds, 0.0, loopStart + _loopPeriodSourceSeconds);
        // 리듬 시계는 링 0번 박(파일의 BeatZeroSeconds)에서 시작하므로 첫 되감기는 그만큼 일찍 온다.
        _firstWrapSourceSeconds = loopStart + _loopPeriodSourceSeconds - _beatZeroSourceSeconds;

        _conductor.ExternalMusic = true;
        _bridge.ActivateDevice();
        ApplyVolume();
        GD.Print($"[AudioDirector] 곡 준비: {track.Id} (길이 {length:0.00}s, 인트로 {loopStart:0.00}s, 반복 {_loopPeriodSourceSeconds:0.00}s, 링 0번 박 {_beatZeroSourceSeconds * 1000:0}ms)"
            + $" — 등록 {(registered ? "생략(이미 있음)" : $"{loadStart - registerStart}ms")}, 로드 {loadedAt - loadStart}ms");
        return true;
    }

    public void ReleaseTrack()
    {
        if (_running)
            StopMusic();
        if (_bridge is not null)
            _bridge.UnloadMusic();

        _track = null;
        _title = "";
        _loop = null;
        _conductor.ExternalMusic = false;
    }

    /// <summary>필터를 건다(lowPass면 로우패스). 곡이 없으면 false.</summary>
    public bool SetMusicFilter(bool lowPass, double hz)
    {
        if (_track is null)
            return false;
        return _bridge.SetFx(PdjeFx.Filter, PdjeFxKey.FilterMode, lowPass ? 1.0 : 0.0)
            && _bridge.SetFx(PdjeFx.Filter, PdjeFxKey.FilterFreq, hz);
    }

    public bool ClearMusicFilter() => _track is not null && _bridge.SetFxEnabled(PdjeFx.Filter, false);

    /// <summary>박 단위 에코. 인자 의미는 문서 기준이며 실제 청감은 AudioLab에서 확인한다.</summary>
    public bool SetMusicEcho(double dryWet, double feedback)
    {
        if (_track is null)
            return false;
        return _bridge.SetFx(PdjeFx.Echo, PdjeFxKey.EchoBps, _conductor.Bpm / 60.0)
            && _bridge.SetFx(PdjeFx.Echo, PdjeFxKey.EchoFeedback, feedback)
            && _bridge.SetFx(PdjeFx.Echo, PdjeFxKey.EchoDryWet, dryWet);
    }

    public bool ClearMusicEcho() => _track is not null && _bridge.SetFxEnabled(PdjeFx.Echo, false);

    /// <summary>올라와 있는 곡의 박 격자를 비트 감지로 분석한다(개발 도구용, 수 초 동기 호출).
    /// 곡의 원래 BPM·첫 박 위치가 실제 오디오와 맞는지 확인하는 데 쓴다.</summary>
    public BeatGridReport? AnalyzeCurrentTrack()
    {
        if (_track is null)
            return null;

        double[] beats = _bridge.DetectBeats(BeatModelPath, _title, _track.Composer, _track.SourceBpm);
        return BeatGridAnalysis.Analyze(beats);
    }

    /// <summary>무기 음악은 전투(포탈 입장 이후)에서만 튼다. 로비는 메트로놈만 쓰고, 곡은 미리
    /// 올려만 둔다(입장 순간 곡을 읽느라 지연되지 않도록).</summary>
    private bool MusicAllowed => _gameManager.CurrentState is GameFlowState.Combat or GameFlowState.WaveClear;

    private void OnConductorStarted()
    {
        if (_track is null || !PdjeAvailable || !MusicAllowed)
            return;

        // Play가 정지 없이 다시 불리면 이전 재생 위치에서 이어지지 않도록 먼저 되감는다.
        StopMusic();
        ApplyTempo(_conductor.Bpm);

        double wait = Math.Max(0.0, CueSettleSeconds - _sinceLastCueSeconds);
        if (!_bridge.IsDeviceActive)
        {
            wait = Math.Max(wait, DeviceWarmupSeconds);
            _bridge.ActivateDevice();
        }

        _conductor.DelayStart(wait + _settings.AudioOffsetMs / 1000.0 + _beatZeroSourceSeconds / _appliedRatio);
        ClockMonitor.Reset();
        _pendingStartUsec = (long)Time.GetTicksUsec() + (long)(wait * 1_000_000.0);
        _musicStarted = false;
        _running = true;
        if (wait <= 0.0)
            StartMusicNow();
    }

    private void OnConductorStopped()
    {
        bool played = _musicStarted;
        StopMusic();
        if (played)
            ReloadTrack();
    }

    /// <summary>한 번 재생하다 멈춘 곡을 내렸다가 다시 올려 처음 상태로 되돌린다 — 멈춘 곡은 내부에 이전 위치의 소리가
    /// 남아 있어, 그대로 다시 틀면 곡이 시작되기 직전에 그 소리가 짧게 샌다. 새로 올린 곡은 처음 입장할 때와 같다.</summary>
    private void ReloadTrack()
    {
        if (_track is null)
            return;

        string trackId = _track.Id;
        ReleaseTrack();
        PrepareTrack(trackId);
    }

    private void StopMusic()
    {
        if (!_running)
            return;

        _running = false;
        if (_musicStarted)
        {
            _bridge.Stop();
            _sinceLastCueSeconds = 0.0;
        }
        _musicStarted = false;
    }

    private void StartMusicNow()
    {
        if (!_bridge.Play())
        {
            GD.PushWarning("[AudioDirector] 음악 재생 시작 실패");
            _running = false;
            return;
        }

        _musicStarted = true;
        _musicStartFrames = _bridge.ConsumedFrames();
        _pausedFrames = 0;
    }

    private void OnWeaponChanged(string weaponId)
    {
        string titleBefore = _title;
        bool conductorWasPlaying = _conductor.IsPlaying;
        PrepareForEquippedWeapon();

        if (!conductorWasPlaying || !MusicAllowed)
            return;

        // 곡이나 템포가 바뀌면 박 0점을 다시 맞춰야 하므로 리듬을 처음부터 다시 시작한다.
        double bpm = _gameManager.ComputeEffectiveBpm(_conductor.Bpm);
        bool bpmChanged = Math.Abs(bpm - _conductor.Bpm) > 1e-6;
        if (_title != titleBefore || (HasTrack && bpmChanged))
        {
            _conductor.SetBpm(bpm);
            _conductor.Play();
        }
    }

    private void OnSettingsChanged() => ApplyVolume();

    private void PrepareForEquippedWeapon()
    {
        string trackId = _overrideTrackId ?? "";
        if (trackId == "" && _gameManager.TryGetWeapon(_gameManager.EquippedWeaponId, out var weapon))
            trackId = weapon.MusicTrackId;

        if (trackId == "")
            ReleaseTrack();
        else if (!PrepareTrack(trackId))
            ReleaseTrack();
    }

    /// <summary>곡 원래 BPM을 지금 리듬 BPM에 맞춘다. 배율이 1이면 늘이지 않는다.</summary>
    private void ApplyTempo(double bpm)
    {
        if (_track is null)
            return;

        double ratio = MusicTempo.StretchRatio(bpm, _track.SourceBpm);
        if (!MusicTempo.IsStretchAcceptable(ratio))
            GD.PushWarning($"[AudioDirector] {_track.Id}: 템포 배율 {ratio:0.00}은 음질 한계({MusicTempo.MinStretchRatio}~{MusicTempo.MaxStretchRatio})를 벗어납니다.");

        if (Math.Abs(ratio - _appliedRatio) > 1e-6)
        {
            _bridge.SetTempo(bpm, _track.SourceBpm);
            _appliedRatio = ratio;
        }
        _loop = new LoopSchedule(_firstWrapSourceSeconds / ratio, _loopPeriodSourceSeconds / ratio);
    }

    private void ApplyVolume()
    {
        if (_track is null)
            return;
        _bridge.SetVolume(_settings.MasterVolume * _settings.MusicVolume);
    }

    /// <summary>임포트된 wav를 PCM 파일로 풀어 루트 DB에 등록한다 — 내보낸 게임에서는 원본 wav
    /// 파일이 없고 임포트된 리소스만 있으므로 항상 리소스에서 다시 쓴다.</summary>
    private bool RegisterFromResource(AudioStreamWav wav, string title, MusicTrackDefinition track)
    {
        DirAccess.MakeDirRecursiveAbsolute(ProjectSettings.GlobalizePath(SourceCacheDir));
        string cachePath = $"{SourceCacheDir}{title}.wav";
        var error = wav.SaveToWav(cachePath);
        if (error != Error.Ok)
        {
            GD.PushWarning($"[AudioDirector] 곡 파일을 쓸 수 없습니다 ({cachePath}): {error}");
            return false;
        }

        return _bridge.RegisterMusic(title, track.Composer, ProjectSettings.GlobalizePath(cachePath), track.SourceBpm);
    }

    /// <summary>오디오 내용이 바뀌면 달라지는 짧은 태그 — 같은 ID의 곡을 다시 내보내도 새 곡으로
    /// 등록되어 이전 DB 항목과 섞이지 않는다(곡 제목에는 SourceBpm도 붙어, BPM을 바꿔도 새로 등록된다).</summary>
    private static string ContentTag(AudioStreamWav wav)
    {
        string hash = Convert.ToHexString(MD5.HashData(wav.Data)).ToLowerInvariant()[..8];
        return $"{hash}{wav.MixRate}{(wav.Stereo ? "s" : "m")}";
    }

    private static string? ParseTrackOverride()
    {
        foreach (string arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith(TrackOverrideArg, StringComparison.Ordinal))
                return arg[TrackOverrideArg.Length..];
        }
        return null;
    }
}
