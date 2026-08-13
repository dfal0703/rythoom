using Godot;
using Rythoom.Adapter.UI;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 전역 일시정지 오버레이. Autoload(씬 기반)라 로비/전투 씬 전환에도 유지된다. ESC로
/// 열고 닫으며, CanvasLayer.ProcessMode = Always라 GetTree().Paused = true 상태에서도
/// 입력을 계속 받는다. 타이틀 화면(GameFlowState.Title)에서는 개입하지 않음 — 타이틀은
/// 자체 Menu 버튼으로 OptionsPanel(scenes/options_panel.tscn)을 직접 연다.
/// </summary>
public partial class PauseMenu : CanvasLayer
{
    private const string OptionsPanelScenePath = "res://scenes/options_panel.tscn";
    private const string TitleScenePath = "res://scenes/title.tscn";

    private GameManager _gameManager = null!;
    private OptionsPanelOverlay _options = null!;

    private Control _menuRoot = null!;

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;

        _gameManager = GetNode<GameManager>("/root/GameManager");

        _menuRoot = GetNode<Control>("%MenuRoot");
        _menuRoot.Visible = false;
        _options = new OptionsPanelOverlay(this, GD.Load<PackedScene>(OptionsPanelScenePath), _menuRoot);

        GetNode<Button>("%ResumeButton").Pressed += Close;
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

    private void OnQuitToTitlePressed()
    {
        Close();
        GetTree().ChangeSceneToFile(TitleScenePath);
    }
}
