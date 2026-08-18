using Godot;
using Rythoom.Adapter.UI;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 전역 일시정지 오버레이. Autoload(씬 기반)라 로비/전투 씬 전환에도 유지된다. ESC로
/// 열고 닫으며, CanvasLayer.ProcessMode = Always라 GetTree().Paused = true 상태에서도
/// 입력을 계속 받는다. 타이틀 화면(GameFlowState.Title)에서는 개입하지 않음 — 타이틀은
/// 자체 Menu 버튼으로 OptionsPanel(scenes/options_panel.tscn)을 직접 연다.
///
/// pause_menu.tscn의 CanvasLayer.layer=100(2026-08-18 사용자 요청: "esc로 메뉴 키면,
/// 다른 화면들에 가려져") — player.tscn의 CombatHud, NoticeCenter 등 다른 CanvasLayer가
/// 전부 기본값(1)이라 트리에 나중에 들어오는 쪽(플레이어 씬이 Autoload보다 늦게
/// 인스턴스화됨)이 그냥 위에 그려져버렸다. 높은 layer 값으로 항상 최상단에 고정하면,
/// MenuRoot 안의 전체화면 Dim(반투명 검정 ColorRect)이 그제야 실제로 다른 화면들을
/// 덮어 어둡게 만든다 — 별도 "다른 화면 어둡게" 로직이 필요 없다.
///
/// "키 가이드" 버튼(2026-08-18 사용자 요청: "지금 스킬 가이드의 내용들은 전부
/// 메뉴에서의 키 가이드 항목 새로 추가해서 거기에 넣어") — OptionsPanel과 똑같은
/// 오버레이 열기/닫기 패턴(OptionsPanelOverlay)을 쓰고 싶었지만 그 클래스가
/// OptionsPanel 타입 하나에 고정돼 있어서(TitleScreen과 공유하는 용도로만 설계됨),
/// KeyGuidePanel은 이 클래스 안에 직접 열기/닫기를 구현했다 — 굳이 제네릭으로
/// 일반화할 만큼 재사용처가 많지 않아서(PauseMenu 하나뿐) 중복을 감수.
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
