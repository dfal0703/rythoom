using Godot;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 조작키 안내 패널 — 예전엔 F1 스킬 가이드 안에 있던 "조작 요약" 부분이었는데,
/// 사용자 요청으로 메뉴(ESC → 일시정지)의 별도 항목으로 옮겼다(2026-08-18: "지금
/// 스킬 가이드의 내용들은 전부 메뉴에서의 키 가이드 항목 새로 추가해서 거기에
/// 넣어") — F1 스킬 가이드는 이제 장착 무기의 콤보 스킬 설명 전용으로 바뀌었다
/// (SkillGuideHud 참고). OptionsPanel과 같은 패턴(Closed 시그널만 쏘고 정리는
/// 호출부(PauseMenu)가 담당).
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
