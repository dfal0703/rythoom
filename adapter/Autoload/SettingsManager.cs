using Godot;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 옵션(오디오/화면/조작) 값 보관 + AudioServer/DisplayServer 적용 + user://settings.cfg
/// 영속화를 담당하는 Autoload. AudioServer/DisplayServer 호출 자체가 전부 Godot 의존이고
/// 값 검증도 클램프뿐이라 Core로 뺄 이유가 없어 여기 한 곳에 둠.
/// </summary>
public partial class SettingsManager : Node
{
    private const string SettingsPath = "user://settings.cfg";
    private const string Section = "options";

    private const string MusicBusName = "Music";
    private const string SfxBusName = "SFX";

    public float MasterVolume { get; private set; } = 1.0f;
    public float MusicVolume { get; private set; } = 0.8f;
    public float SfxVolume { get; private set; } = 0.8f;
    public bool Fullscreen { get; private set; } = false;
    public bool VSync { get; private set; } = true;

    /// <summary>FpsController.MouseSensitivity(기본 감도)에 곱해지는 배율. 1.0 = 100%.</summary>
    public float MouseSensitivity { get; private set; } = 1.0f;

    /// <summary>Project DJ 음악을 틀라고 호출한 시점부터 실제로 들리기까지의 지연(ms) —
    /// 버퍼 48프레임 기준 실측 약 142. AudioDirector가 이만큼 리듬의 0점을 미뤄서
    /// 화면의 박과 들리는 박을 맞춘다. 장치마다 다르므로 사용자가 조정할 수 있다.</summary>
    public const int DefaultAudioOffsetMs = 142;
    public int AudioOffsetMs { get; private set; } = DefaultAudioOffsetMs;

    [Signal]
    public delegate void SettingsChangedEventHandler();

    public override void _Ready()
    {
        Load();
        Apply();
    }

    public void SetMasterVolume(float linear)
    {
        MasterVolume = Mathf.Clamp(linear, 0f, 1f);
        ApplyVolume("Master", MasterVolume);
        EmitSignal(SignalName.SettingsChanged);
    }

    public void SetMusicVolume(float linear)
    {
        MusicVolume = Mathf.Clamp(linear, 0f, 1f);
        ApplyVolume(MusicBusName, MusicVolume);
        EmitSignal(SignalName.SettingsChanged);
    }

    public void SetSfxVolume(float linear)
    {
        SfxVolume = Mathf.Clamp(linear, 0f, 1f);
        ApplyVolume(SfxBusName, SfxVolume);
        EmitSignal(SignalName.SettingsChanged);
    }

    public void SetFullscreen(bool value)
    {
        Fullscreen = value;
        ApplyDisplay();
        EmitSignal(SignalName.SettingsChanged);
    }

    public void SetVSync(bool value)
    {
        VSync = value;
        ApplyDisplay();
        EmitSignal(SignalName.SettingsChanged);
    }

    public void SetMouseSensitivity(float multiplier)
    {
        MouseSensitivity = Mathf.Clamp(multiplier, 0.1f, 3.0f);
        EmitSignal(SignalName.SettingsChanged);
    }

    public void SetAudioOffsetMs(int milliseconds)
    {
        AudioOffsetMs = Mathf.Clamp(milliseconds, 0, 500);
        EmitSignal(SignalName.SettingsChanged);
    }

    public void ResetToDefaults()
    {
        MasterVolume = 1.0f;
        MusicVolume = 0.8f;
        SfxVolume = 0.8f;
        Fullscreen = false;
        VSync = true;
        MouseSensitivity = 1.0f;
        AudioOffsetMs = DefaultAudioOffsetMs;
        Apply();
        EmitSignal(SignalName.SettingsChanged);
    }

    public void Save()
    {
        var cfg = new ConfigFile();
        cfg.SetValue(Section, "master_volume", MasterVolume);
        cfg.SetValue(Section, "music_volume", MusicVolume);
        cfg.SetValue(Section, "sfx_volume", SfxVolume);
        cfg.SetValue(Section, "fullscreen", Fullscreen);
        cfg.SetValue(Section, "vsync", VSync);
        cfg.SetValue(Section, "mouse_sensitivity", MouseSensitivity);
        cfg.SetValue(Section, "audio_offset_ms", AudioOffsetMs);

        var err = cfg.Save(SettingsPath);
        if (err != Error.Ok)
            GD.PushError($"설정 저장 실패: {err}");
    }

    private void Load()
    {
        var cfg = new ConfigFile();
        if (cfg.Load(SettingsPath) != Error.Ok)
            return; // 파일이 없으면(첫 실행) 기본값 유지

        MasterVolume = cfg.GetValue(Section, "master_volume", MasterVolume).AsSingle();
        MusicVolume = cfg.GetValue(Section, "music_volume", MusicVolume).AsSingle();
        SfxVolume = cfg.GetValue(Section, "sfx_volume", SfxVolume).AsSingle();
        Fullscreen = cfg.GetValue(Section, "fullscreen", Fullscreen).AsBool();
        VSync = cfg.GetValue(Section, "vsync", VSync).AsBool();
        MouseSensitivity = cfg.GetValue(Section, "mouse_sensitivity", MouseSensitivity).AsSingle();
        AudioOffsetMs = Mathf.Clamp(cfg.GetValue(Section, "audio_offset_ms", AudioOffsetMs).AsInt32(), 0, 500);
    }

    private void Apply()
    {
        ApplyVolume("Master", MasterVolume);
        ApplyVolume(MusicBusName, MusicVolume);
        ApplyVolume(SfxBusName, SfxVolume);
        ApplyDisplay();
    }

    private static void ApplyVolume(string busName, float linear)
    {
        int idx = AudioServer.GetBusIndex(busName);
        if (idx < 0)
            return;
        AudioServer.SetBusVolumeLinear(idx, linear);
    }

    private void ApplyDisplay()
    {
        DisplayServer.WindowSetMode(Fullscreen
            ? DisplayServer.WindowMode.Fullscreen
            : DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetVsyncMode(VSync
            ? DisplayServer.VSyncMode.Enabled
            : DisplayServer.VSyncMode.Disabled);
    }
}
