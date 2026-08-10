using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>타이틀 화면. Start/Menu/Quit 버튼. 유니크 이름(%StartButton 등)으로
/// title.tscn의 버튼 노드를 찾는다 — 경로 대신 unique_name_in_owner 사용.
/// Menu 버튼은 OptionsPanel(scenes/options_panel.tscn)을 오버레이로 띄운다 — 인게임
/// ESC 일시정지(PauseMenu.cs)에서 여는 것과 같은 씬을 재사용.</summary>
public partial class TitleScreen : Control
{
    private const string OptionsPanelScenePath = "res://scenes/options_panel.tscn";

    private VBoxContainer _buttonBox = null!;
    private PackedScene _optionsPanelScene = null!;
    private OptionsPanel? _optionsPanelInstance;

    public override void _Ready()
    {
        GetNode<GameManager>("/root/GameManager").TransitionTo(GameFlowState.Title);

        _buttonBox = GetNode<VBoxContainer>("ButtonBox");
        _optionsPanelScene = GD.Load<PackedScene>(OptionsPanelScenePath);

        GetNode<Button>("%StartButton").Pressed += OnStartPressed;
        GetNode<Button>("%MenuButton").Pressed += OnMenuPressed;
        GetNode<Button>("%QuitButton").Pressed += OnQuitPressed;
    }

    private void OnStartPressed()
    {
        GetTree().ChangeSceneToFile("res://scenes/lobby.tscn");
    }

    private void OnMenuPressed()
    {
        if (_optionsPanelInstance is not null)
            return;

        _optionsPanelInstance = _optionsPanelScene.Instantiate<OptionsPanel>();
        _optionsPanelInstance.Closed += OnOptionsClosed;
        AddChild(_optionsPanelInstance);
        _buttonBox.Visible = false;
    }

    private void OnOptionsClosed()
    {
        if (_optionsPanelInstance is null)
            return;
        _optionsPanelInstance.QueueFree();
        _optionsPanelInstance = null;
        _buttonBox.Visible = true;
    }

    private void OnQuitPressed()
    {
        GetTree().Quit();
    }
}
