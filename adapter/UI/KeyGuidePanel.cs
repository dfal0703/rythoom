using Godot;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 조작키 안내 패널 — 메뉴(ESC → 일시정지)의 별도 항목. 무기 콤보 스킬 설명은
/// SkillGuideHud(F1)가 따로 담당한다. OptionsPanel과 같은 패턴(Closed 시그널만
/// 쏘고 정리는 호출부인 PauseMenu가 담당).
/// </summary>
public partial class KeyGuidePanel : Control
{
    [Signal]
    public delegate void ClosedEventHandler();

    public override void _Ready()
    {
        GetNode<Button>("%BackButton").Pressed += OnBackPressed;
    }

    private void OnBackPressed()
    {
        EmitSignal(SignalName.Closed);
    }
}
