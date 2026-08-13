using Godot;

namespace Rythoom.Adapter.UI;

/// <summary>
/// OptionsPanel(scenes/options_panel.tscn)을 오버레이로 열고 닫는 공통 로직 —
/// TitleScreen과 PauseMenu가 "뒤에 있는 UI"(버튼 박스/메뉴 루트)만 다를 뿐 똑같은
/// 인스턴스화/Closed 구독/뒤 UI 토글 순서를 각자 구현하고 있던 것을 한 곳으로 모음.
/// </summary>
public sealed class OptionsPanelOverlay
{
    private readonly Node _host;
    private readonly PackedScene _scene;
    private readonly Control _background;

    public OptionsPanel? Instance { get; private set; }

    public OptionsPanelOverlay(Node host, PackedScene scene, Control background)
    {
        _host = host;
        _scene = scene;
        _background = background;
    }

    public void Open()
    {
        if (Instance is not null)
            return;

        Instance = _scene.Instantiate<OptionsPanel>();
        Instance.Closed += Close;
        _host.AddChild(Instance);
        _background.Visible = false;
    }

    public void Close()
    {
        if (Instance is null)
            return;

        Instance.QueueFree();
        Instance = null;
        _background.Visible = true;
    }
}
