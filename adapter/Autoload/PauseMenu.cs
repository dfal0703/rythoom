using Godot;
using Rythoom.Adapter.UI;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 전역 일시정지 오버레이. Autoload(씬 기반)라 로비/전투 씬 전환에도 유지된다. ESC로
/// 열고 닫으며, CanvasLayer.ProcessMode = Always라 GetTree().Paused = true 상태에서도
/// 입력을 계속 받는다. 타이틀 화면(GameFlowState.Title)에서는 개입하지 않음 — 타이틀은
/// 자체 Menu 버튼으로 OptionsPanel(scenes/options_panel.tscn)을 직접 연다.
///
/// CanvasLayer.layer=100으로 다른 화면(CombatHud, NoticeCenter 등, 전부 기본값 1)보다
/// 항상 위에 그려지게 고정 — MenuRoot의 전체화면 Dim이 다른 화면들을 실제로 덮어야
/// 하므로 필요하다.
///
/// 키 가이드 패널은 OptionsPanelOverlay(OptionsPanel 전용으로 고정된 제네릭 패턴)를
/// 재사용하지 않고 이 클래스 안에 직접 열기/닫기를 구현했다 — 재사용처가 이거
/// 하나뿐이라 일반화 비용이 안 맞음.
/// </summary>
public partial class PauseMenu : CanvasLayer
{
    private const string OptionsPanelScenePath = "res://scenes/options_panel.tscn";
    private const string KeyGuidePanelScenePath = "res://scenes/key_guide_panel.tscn";
    private const string TitleScenePath = "res://scenes/title.tscn";

    private GameManager _gameManager = null!;
    private OptionsPanelOverlay _options = null!;
    private KeyGuidePanel? _keyGuideInstance;

    private Control _menuRoot = null!;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;

        _gameManager = GetNode<GameManager>("/root/GameManager");

        _menuRoot = GetNode<Control>("%MenuRoot");
        _menuRoot.Visible = false;
        _options = new OptionsPanelOverlay(this, GD.Load<PackedScene>(OptionsPanelScenePath), _menuRoot);

        GetNode<Button>("%ResumeButton").Pressed += Close;
        GetNode<Button>("%KeyGuideButton").Pressed += OpenKeyGuide;
        GetNode<Button>("%OptionsButton").Pressed += _options.Open;
        GetNode<Button>("%QuitToTitleButton").Pressed += OnQuitToTitlePressed;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Keycode: Key.Escape, Pressed: true })
            return;
        if (_gameManager.CurrentState == GameFlowState.Title)
            return;

        if (_options.Instance is not null)
        {
            _options.Close();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_keyGuideInstance is not null)
        {
            CloseKeyGuide();
            GetViewport().SetInputAsHandled();
            return;
        }

        if (_menuRoot.Visible)
            Close();
        else
            Open();
        GetViewport().SetInputAsHandled();
    }

    private void Open()
    {
        GetTree().Paused = true;
        _menuRoot.Visible = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
    }

    private void Close()
    {
        GetTree().Paused = false;
        _menuRoot.Visible = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void OpenKeyGuide()
    {
        if (_keyGuideInstance is not null)
            return;

        _keyGuideInstance = GD.Load<PackedScene>(KeyGuidePanelScenePath).Instantiate<KeyGuidePanel>();
        _keyGuideInstance.Closed += CloseKeyGuide;
        AddChild(_keyGuideInstance);
        _menuRoot.Visible = false;
    }

    private void CloseKeyGuide()
    {
        if (_keyGuideInstance is null)
            return;

        _keyGuideInstance.QueueFree();
        _keyGuideInstance = null;
        _menuRoot.Visible = true;
    }

    private void OnQuitToTitlePressed()
    {
        Close();
        GetTree().ChangeSceneToFile(TitleScenePath);
    }
}
