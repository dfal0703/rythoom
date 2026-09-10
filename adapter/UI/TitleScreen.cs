using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>타이틀 화면. Start/Menu/Quit 버튼. 유니크 이름(%StartButton 등)으로
/// title.tscn의 버튼 노드를 찾는다 — 경로 대신 unique_name_in_owner 사용.
/// Menu 버튼은 OptionsPanel(scenes/options_panel.tscn)을 오버레이로 띄운다 — 인게임
/// ESC 일시정지(PauseMenu.cs)에서 여는 것과 같은 씬을 재사용.
///
/// 타이틀로 돌아오는 경로(DeathScreen/PauseMenu 등)가 여럿이라 각각에 리셋을
/// 흩어두는 대신, title.tscn이 뜨는 유일한 지점인 여기서 GameManager.ResetAll() +
/// NoticeCenter.ClearAll()을 한 번에 호출한다 — 새 진입 경로가 생겨도 리셋이
/// 빠지지 않는다.</summary>
public partial class TitleScreen : Control
{
    private const string OptionsPanelScenePath = "res://scenes/options_panel.tscn";

    private OptionsPanelOverlay _options = null!;

    public override void _Ready()
    {
        var gameManager = GetNode<GameManager>("/root/GameManager");
        gameManager.TransitionTo(GameFlowState.Title);
        gameManager.ResetAll();
        GetNode<NoticeCenter>("/root/NoticeCenter").ClearAll();

        // 다른 경로가 Paused 해제를 빠뜨려도 타이틀에서는 항상 풀린 상태여야 한다.
        GetTree().Paused = false;

        // PauseMenu.Close()가 마우스를 Captured로 둔 채 넘어올 수 있어, 여기서 다시
        // Visible로 풀어야 커서가 잠기지 않는다.
        Input.MouseMode = Input.MouseModeEnum.Visible;

        var buttonBox = GetNode<VBoxContainer>("ButtonBox");
        _options = new OptionsPanelOverlay(this, GD.Load<PackedScene>(OptionsPanelScenePath), buttonBox);

        GetNode<Button>("%StartButton").Pressed += OnStartPressed;
        GetNode<Button>("%MenuButton").Pressed += _options.Open;
        GetNode<Button>("%QuitButton").Pressed += OnQuitPressed;
    }

    private void OnStartPressed()
    {
        GetTree().ChangeSceneToFile("res://scenes/lobby.tscn");
    }

    private void OnQuitPressed()
    {
        GetTree().Quit();
    }
}
