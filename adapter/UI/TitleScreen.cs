using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>타이틀 화면. Start/Menu/Quit 버튼. 유니크 이름(%StartButton 등)으로
/// title.tscn의 버튼 노드를 찾는다 — 경로 대신 unique_name_in_owner 사용.
/// Menu 버튼은 OptionsPanel(scenes/options_panel.tscn)을 오버레이로 띄운다 — 인게임
/// ESC 일시정지(PauseMenu.cs)에서 여는 것과 같은 씬을 재사용.
///
/// 2026-08-18 사용자 요청: "어떤 이유로든 타이틀 화면으로 돌아가면, 모든 타이머와
/// 모든 값이 초기화 되어야 해." — DeathScreen/PauseMenu 등 타이틀로 돌아오는 경로가
/// 여러 개라 그 각각에 리셋 호출을 흩어두는 대신, "타이틀 화면이 실제로 뜨는
/// 유일한 지점"인 여기 한 곳에서 GameManager.ResetAll() + NoticeCenter.ClearAll()을
/// 부른다 — 어떤 경로로 왔든 title.tscn이 로드되면 이 _Ready가 반드시 실행되므로
/// 새 진입 경로가 생겨도 리셋을 빠뜨릴 일이 없다.</summary>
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

        // DeathScreen(사망 화면)이나 PauseMenu 둘 다 이미 Paused를 풀고 넘어오지만,
        // 혹시 다른 경로가 빠뜨려도 타이틀에서는 항상 확실히 풀린 상태여야 한다.
        GetTree().Paused = false;

        // 인게임(ESC로 일시정지 후 타이틀로 나가기)에서 넘어올 때 PauseMenu.Close()가
        // 마우스를 Captured로 되돌려놓은 채라, 여기서 다시 Visible로 풀어주지 않으면
        // 타이틀 화면에서 커서가 잠긴 채로 남는 버그가 있었다.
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
