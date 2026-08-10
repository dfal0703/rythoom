using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 옵션 UI. 타이틀 메뉴(TitleScreen)와 인게임 일시정지(PauseMenu) 양쪽에서 같은 씬을
/// 재사용한다. SettingsManager 값을 컨트롤에 반영하고, 조작 시 즉시 적용(오디오는
/// 슬라이더 드래그 중에도 실시간 반영) + 드래그가 끝나거나 체크박스가 바뀌면 저장.
/// Back 버튼을 누르면 Closed 시그널만 쏘고, 정리(부모에서 제거)는 호출부가 담당한다.
/// </summary>
public partial class OptionsPanel : Control
{
    [Signal]
    public delegate void ClosedEventHandler();

    private SettingsManager _settings = null!;

    private HSlider _masterSlider = null!;
    private HSlider _musicSlider = null!;
    private HSlider _sfxSlider = null!;
    private Label _masterValueLabel = null!;
    private Label _musicValueLabel = null!;
    private Label _sfxValueLabel = null!;
    private CheckBox _fullscreenCheck = null!;
    private CheckBox _vsyncCheck = null!;
    private HSlider _sensitivitySlider = null!;
    private Label _sensitivityValueLabel = null!;

    public override void _Ready()
    {
        _settings = GetNode<SettingsManager>("/root/SettingsManager");

        _masterSlider = GetNode<HSlider>("%MasterVolumeSlider");
        _musicSlider = GetNode<HSlider>("%MusicVolumeSlider");
        _sfxSlider = GetNode<HSlider>("%SfxVolumeSlider");
        _masterValueLabel = GetNode<Label>("%MasterVolumeValueLabel");
        _musicValueLabel = GetNode<Label>("%MusicVolumeValueLabel");
        _sfxValueLabel = GetNode<Label>("%SfxVolumeValueLabel");
        _fullscreenCheck = GetNode<CheckBox>("%FullscreenCheck");
        _vsyncCheck = GetNode<CheckBox>("%VSyncCheck");
        _sensitivitySlider = GetNode<HSlider>("%MouseSensitivitySlider");
        _sensitivityValueLabel = GetNode<Label>("%MouseSensitivityValueLabel");

        RefreshFromSettings();

        _masterSlider.ValueChanged += v =>
        {
            _settings.SetMasterVolume((float)v / 100f);
            UpdateValueLabel(_masterValueLabel, v);
        };
        _musicSlider.ValueChanged += v =>
        {
            _settings.SetMusicVolume((float)v / 100f);
            UpdateValueLabel(_musicValueLabel, v);
        };
        _sfxSlider.ValueChanged += v =>
        {
            _settings.SetSfxVolume((float)v / 100f);
            UpdateValueLabel(_sfxValueLabel, v);
        };
        _sensitivitySlider.ValueChanged += v =>
        {
            _settings.SetMouseSensitivity((float)v / 100f);
            UpdateValueLabel(_sensitivityValueLabel, v);
        };

        _masterSlider.DragEnded += changed => { if (changed) _settings.Save(); };
        _musicSlider.DragEnded += changed => { if (changed) _settings.Save(); };
        _sfxSlider.DragEnded += changed => { if (changed) _settings.Save(); };
        _sensitivitySlider.DragEnded += changed => { if (changed) _settings.Save(); };

        _fullscreenCheck.Toggled += pressed =>
        {
            _settings.SetFullscreen(pressed);
            _settings.Save();
        };
        _vsyncCheck.Toggled += pressed =>
        {
            _settings.SetVSync(pressed);
            _settings.Save();
        };

        GetNode<Button>("%ResetButton").Pressed += OnResetPressed;
        GetNode<Button>("%BackButton").Pressed += OnBackPressed;
    }

    private void RefreshFromSettings()
    {
        _masterSlider.SetValueNoSignal(Mathf.Round(_settings.MasterVolume * 100));
        _musicSlider.SetValueNoSignal(Mathf.Round(_settings.MusicVolume * 100));
        _sfxSlider.SetValueNoSignal(Mathf.Round(_settings.SfxVolume * 100));
        _sensitivitySlider.SetValueNoSignal(Mathf.Round(_settings.MouseSensitivity * 100));

        UpdateValueLabel(_masterValueLabel, _masterSlider.Value);
        UpdateValueLabel(_musicValueLabel, _musicSlider.Value);
        UpdateValueLabel(_sfxValueLabel, _sfxSlider.Value);
        UpdateValueLabel(_sensitivityValueLabel, _sensitivitySlider.Value);

        _fullscreenCheck.SetPressedNoSignal(_settings.Fullscreen);
        _vsyncCheck.SetPressedNoSignal(_settings.VSync);
    }

    private static void UpdateValueLabel(Label label, double value)
    {
        label.Text = $"{Mathf.RoundToInt(value)}%";
    }

    private void OnResetPressed()
    {
        _settings.ResetToDefaults();
        _settings.Save();
        RefreshFromSettings();
    }

    private void OnBackPressed()
    {
        EmitSignal(SignalName.Closed);
    }
}
