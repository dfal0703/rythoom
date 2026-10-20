using System;
using System.Globalization;
using System.Text;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Core.Audio;

namespace Rythoom.Adapter.Audio;

/// <summary>
/// 사운드 환경 점검용 개발 씬(scenes/dev/audio_lab.tscn, 에디터에서 F6). 곡을 고르고 리듬
/// 시계와 함께 틀어서 박 깜빡임을 눈으로, 소리를 귀로 맞춰 볼 수 있고, 지연 보정·템포·
/// 필터·에코·볼륨·일시정지·루프·비트 감지를 확인한다. 실행 인자 `-- selftest`를 주면
/// 같은 흐름을 자동으로 돌리며 시각 로그를 남긴다(루프백 녹음과 대조하는 용도).
/// ESC 일시정지 메뉴는 게임과 같은 경로를 그대로 탄다.
/// </summary>
public partial class AudioLab : Control
{
    private const string MusicDir = "res://resources/music/";
    private const string SelfTestArg = "selftest";
    private const string WeaponsArg = "weapons";
    private const string TrackArg = "track=";
    private const string LongArg = "long";
    private const string SelfTestTrack = "test_burst_50bpm";

    private Conductor _conductor = null!;
    private AudioDirector _director = null!;
    private SettingsManager _settings = null!;
    private GameManager _game = null!;

    private Label _status = null!;
    private ColorRect _flash = null!;
    private string[] _trackIds = Array.Empty<string>();
    private int _trackIndex;
    private double _bpm = 50.0;
    private int _filterMode;
    private bool _echo;
    private string _analysis = "";

    private bool _selfTest;
    private ulong _selfTestStartUsec;
    private double _nextSyncLog;
    private int _selfTestStep;
    private (double At, string Name, Action Run)[] _steps = Array.Empty<(double, string, Action)>();

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        _conductor = GetNode<Conductor>("/root/Conductor");
        _director = GetNode<AudioDirector>("/root/AudioDirector");
        _settings = GetNode<SettingsManager>("/root/SettingsManager");
        _game = GetNode<GameManager>("/root/GameManager");
        _game.TransitionTo(GameFlowState.Combat);

        BuildUi();
        _trackIds = ListTrackIds();
        _selfTest = Array.IndexOf(OS.GetCmdlineUserArgs(), SelfTestArg) >= 0;
        if (_selfTest)
        {
            string selfTestTrack = SelfTestTrack;
            foreach (string arg in OS.GetCmdlineUserArgs())
            {
                if (arg.StartsWith(TrackArg, StringComparison.Ordinal))
                    selfTestTrack = arg[TrackArg.Length..];
            }
            _trackIndex = Math.Max(0, Array.IndexOf(_trackIds, selfTestTrack));
            string[] userArgs = OS.GetCmdlineUserArgs();
            _steps = Array.IndexOf(userArgs, WeaponsArg) >= 0 ? BuildWeaponSteps()
                : Array.IndexOf(userArgs, LongArg) >= 0 ? BuildLongSteps()
                : BuildSelfTestSteps();
        }
        SelectTrack();
    }

    public override void _ExitTree()
    {
        _conductor.Stop();
        _director.ReleaseTrack();
    }

    public override void _Process(double delta)
    {
        UpdateFlash();
        _status.Text = BuildStatus();
        if (_selfTest)
            RunSelfTest();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Pressed: true, Echo: false } key)
            return;

        switch (key.Keycode)
        {
            case Key.Space: TogglePlay(); break;
            case Key.Tab: _trackIndex = (_trackIndex + 1) % Math.Max(1, _trackIds.Length); SelectTrack(); break;
            case Key.Bracketleft: ChangeBpm(-5.0); break;
            case Key.Bracketright: ChangeBpm(5.0); break;
            case Key.F: CycleFilter(); break;
            case Key.E: ToggleEcho(); break;
            case Key.Comma: _settings.SetAudioOffsetMs(_settings.AudioOffsetMs - 10); break;
            case Key.Period: _settings.SetAudioOffsetMs(_settings.AudioOffsetMs + 10); break;
            case Key.Minus: _settings.SetMusicVolume(_settings.MusicVolume - 0.1f); break;
            case Key.Equal: _settings.SetMusicVolume(_settings.MusicVolume + 0.1f); break;
            case Key.D: _ = RunAnalysis(); break;
            case Key.S when key.CtrlPressed: _settings.Save(); break;
            case Key.R: _settings.SetAudioOffsetMs(SettingsManager.DefaultAudioOffsetMs); break;
            default: return;
        }
        GetViewport().SetInputAsHandled();
    }

    private void TogglePlay()
    {
        if (_conductor.IsPlaying)
        {
            _conductor.Stop();
            return;
        }

        _conductor.SetBpm(_bpm);
        _conductor.Play();
    }

    private void SelectTrack()
    {
        if (_trackIds.Length == 0)
            return;

        bool wasPlaying = _conductor.IsPlaying;
        _conductor.Stop();
        _filterMode = 0;
        _echo = false;
        _analysis = "";
        if (!_director.PrepareTrack(_trackIds[_trackIndex]))
            GD.Print($"[AudioLab] 곡을 올리지 못했습니다: {_trackIds[_trackIndex]}");
        else
            _bpm = _director.CurrentSourceBpm;
        if (wasPlaying)
            TogglePlay();
    }

    private void ChangeBpm(double delta)
    {
        _bpm = Math.Clamp(_bpm + delta, 30.0, 200.0);
        if (!_conductor.IsPlaying)
            return;

        _conductor.SetBpm(_bpm);
        _conductor.Play();
    }

    private void CycleFilter()
    {
        _filterMode = (_filterMode + 1) % 3;
        switch (_filterMode)
        {
            case 0: _director.ClearMusicFilter(); break;
            case 1: _director.SetMusicFilter(lowPass: true, 500.0); break;
            case 2: _director.SetMusicFilter(lowPass: false, 3000.0); break;
        }
    }

    private void ToggleEcho()
    {
        _echo = !_echo;
        if (_echo)
            _director.SetMusicEcho(0.5, 0.4);
        else
            _director.ClearMusicEcho();
    }

    private async System.Threading.Tasks.Task RunAnalysis()
    {
        _analysis = "비트 감지 분석 중... (수 초 멈춥니다)";
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);

        var report = _director.AnalyzeCurrentTrack();
        _analysis = report is null
            ? "비트 감지 실패 (곡 또는 모델 확인)"
            : string.Create(CultureInfo.InvariantCulture,
                $"감지: {report.Bpm:0.00} BPM / 첫 박 {report.FirstBeatSeconds * 1000:0.0}ms / 박 {report.BeatCount}개 / 최대 편차 {report.MaxDeviationSeconds * 1000:0.0}ms");
    }

    private string BuildStatus()
    {
        var sb = new StringBuilder();
        sb.AppendLine("[Space] 재생/정지  [Tab] 곡 변경  [ ] ] BPM  [F] 필터  [E] 에코  [, .] 지연보정  [- =] 볼륨  [D] 비트감지  [R] 보정 초기화  [Ctrl+S] 저장  [Esc] 일시정지");
        sb.AppendLine();
        sb.AppendLine($"Project DJ : {(_director.PdjeAvailable ? "사용 가능" : "사용 안 함 (기본 오디오 경로)")}");
        sb.AppendLine($"곡         : {(_trackIds.Length == 0 ? "-" : _trackIds[_trackIndex])}  (올라옴: {(_director.HasTrack ? _director.CurrentTrackId : "없음")})");
        sb.AppendLine($"리듬 BPM   : {_conductor.Bpm:0.0}   {(_conductor.IsPlaying ? "재생 중" : "정지")}   일시정지: {GetTree().Paused}");
        double pos = _conductor.SongPositionSeconds;
        long beat = (long)Math.Floor(pos / _conductor.SecondsPerBeat);
        sb.AppendLine($"리듬 시계  : {pos:0.000}s   박 {beat} (마디 내 {beat % 4 + 1}/4)");
        sb.AppendLine($"오디오 시계: {_director.AudioSeconds:0.000}s   드리프트 {_director.ClockMonitor.DriftSeconds * 1000:+0.0;-0.0;0.0}ms (최대 {_director.ClockMonitor.MaxAbsDriftSeconds * 1000:0.0}ms, 기준 {_director.ClockMonitor.OffsetSeconds * 1000:0.0}ms)");
        sb.AppendLine($"루프       : {_director.LoopSeconds:0.00}s 마다   시작한 바퀴 {_director.LoopsStarted}");
        sb.AppendLine($"지연 보정  : {_settings.AudioOffsetMs}ms   음악 볼륨 {_settings.MusicVolume:0.0} × 마스터 {_settings.MasterVolume:0.0}");
        sb.AppendLine($"필터       : {(_filterMode == 0 ? "끔" : _filterMode == 1 ? "로우패스 500Hz" : "하이패스 3000Hz")}   에코: {(_echo ? "켬" : "끔")}");
        if (_analysis != "")
            sb.AppendLine(_analysis);
        return sb.ToString();
    }

    private void UpdateFlash()
    {
        if (!_conductor.IsPlaying)
        {
            _flash.Color = new Color(0.15f, 0.15f, 0.15f);
            return;
        }

        double phase = _conductor.GetBeatPhase();
        long beat = (long)Math.Floor(_conductor.SongPositionSeconds / _conductor.SecondsPerBeat);
        float strength = (float)Math.Clamp(1.0 - phase * 4.0, 0.0, 1.0);
        var baseColor = beat % 4 == 0 ? new Color(1.0f, 0.6f, 0.2f) : new Color(0.3f, 0.8f, 1.0f);
        _flash.Color = new Color(0.15f, 0.15f, 0.15f).Lerp(baseColor, strength);
    }

    private void BuildUi()
    {
        var background = new ColorRect { Color = new Color(0.08f, 0.08f, 0.1f) };
        background.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(background);

        _flash = new ColorRect { CustomMinimumSize = new Vector2(240, 240) };
        _flash.SetAnchorsPreset(LayoutPreset.TopRight);
        _flash.OffsetLeft = -280;
        _flash.OffsetTop = 24;
        _flash.OffsetRight = -40;
        _flash.OffsetBottom = 264;
        AddChild(_flash);

        _status = new Label();
        _status.SetAnchorsPreset(LayoutPreset.TopLeft);
        _status.Position = new Vector2(24, 24);
        _status.Size = new Vector2(1200, 600);
        AddChild(_status);
    }

    private static string[] ListTrackIds()
    {
        var ids = new System.Collections.Generic.List<string>();
        foreach (string file in DirAccess.GetFilesAt(MusicDir))
        {
            if (file.EndsWith(".tres", StringComparison.Ordinal))
                ids.Add(file[..^".tres".Length]);
        }
        ids.Sort(StringComparer.Ordinal);
        return ids.ToArray();
    }

    // 시작/일시정지/필터/정지/재시작/연속 재시작을 차례로 밟는 자동 점검 시나리오. 단계 시각은
    // 일시정지와 무관한 실제 경과 시간이다. SYNC 줄(리듬 시계 ↔ 실제 시각)과 EVT 줄을
    // 루프백 녹음과 대조한다.
    private (double, string, Action)[] BuildSelfTestSteps() => new (double, string, Action)[]
    {
        (0.0, "play#1", PlayAtLabBpm),
        (22.0, "pause", () => GetTree().Paused = true),
        (24.0, "resume", () => GetTree().Paused = false),
        (30.0, "lowpass500 on", () => _director.SetMusicFilter(true, 500.0)),
        (34.0, "filter off", () => _director.ClearMusicFilter()),
        (46.0, "stop", () => _conductor.Stop()),
        (48.0, "play#2", PlayAtLabBpm),
        (54.0, "play#3 (restart without stop)", PlayAtLabBpm),
        (61.0, "stop", () => _conductor.Stop()),
    };

    // 곡 전체(인트로 + 첫 반복 되감기)를 끊김 없이 재생하는 시나리오 — 인트로 길이 + 여유까지 돈다.
    private (double, string, Action)[] BuildLongSteps() => new (double, string, Action)[]
    {
        (0.0, "play (long)", PlayAtLabBpm),
        (165.0, "stop", () => _conductor.Stop()),
    };

    // 무기를 바꿔 템포가 달라지는 흐름(시간 늘이기 + 리듬 재시작)을 밟는 시나리오.
    private (double, string, Action)[] BuildWeaponSteps() => new (double, string, Action)[]
    {
        (0.0, "play (shotgun 50 BPM)", PlayAtLabBpm),
        (8.0, "equip melee (65 BPM)", () => _game.SetEquippedWeapon("melee")),
        (20.0, "equip shotgun (50 BPM)", () => _game.SetEquippedWeapon("shotgun")),
        (30.0, "stop", () => _conductor.Stop()),
    };

    private void PlayAtLabBpm()
    {
        _conductor.SetBpm(_bpm);
        _conductor.Play();
    }

    private void RunSelfTest()
    {
        if (_selfTestStartUsec == 0)
            _selfTestStartUsec = Time.GetTicksUsec();
        double wall = (Time.GetTicksUsec() - _selfTestStartUsec) / 1_000_000.0;

        if (wall >= _nextSyncLog)
        {
            _nextSyncLog = wall + 0.1;
            GD.Print(string.Create(CultureInfo.InvariantCulture,
                $"SYNC pos={_conductor.SongPositionSeconds:0.0000} unix={Time.GetUnixTimeFromSystem():0.0000} paused={(GetTree().Paused ? 1 : 0)} bpm={_conductor.Bpm:0.00} audio={_director.AudioSeconds:0.0000} loops={_director.LoopsStarted}"));
        }

        if (_selfTestStep < _steps.Length && wall >= _steps[_selfTestStep].At)
        {
            var step = _steps[_selfTestStep++];
            GD.Print(string.Create(CultureInfo.InvariantCulture,
                $"EVT t={wall:0.000} unix={Time.GetUnixTimeFromSystem():0.0000} {step.Name}"));
            step.Run();
        }
        else if (_selfTestStep >= _steps.Length && wall >= _steps[^1].At + 1.5)
        {
            GD.Print(string.Create(CultureInfo.InvariantCulture,
                $"SUMMARY loops={_director.LoopsStarted} maxDriftMs={_director.ClockMonitor.MaxAbsDriftSeconds * 1000:0.0} driftMs={_director.ClockMonitor.DriftSeconds * 1000:0.0} offsetMs={_director.ClockMonitor.OffsetSeconds * 1000:0.0}"));
            GetTree().Quit();
        }
    }
}
