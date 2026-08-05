using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>타이틀 화면. Start/Menu/Quit 버튼. 유니크 이름(%StartButton 등)으로
/// title.tscn의 버튼 노드를 찾는다 — 경로 대신 unique_name_in_owner 사용.</summary>
public partial class TitleScreen : Control
{
    public override void _Ready()
    {
        GetNode<GameManager>("/root/GameManager").TransitionTo(GameFlowState.Title);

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
        // TODO: 옵션/설정 화면 미기획 상태 — 추후 구현.
        GD.Print("[TitleScreen] Menu — 아직 구현되지 않음");
    }

    private void OnQuitPressed()
    {
        GetTree().Quit();
    }
}
