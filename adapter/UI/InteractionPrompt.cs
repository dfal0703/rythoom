using Godot;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 조준선(Reticle) 오른쪽에 뜨는 상호작용 안내창(2026-08-18 사용자 요청: "조준선
/// 오른쪽 부분에, 상호작용 창이 활성화 됨 ... '오브젝트 이름' 줄바꿈 후
/// '상호작용 - F키' 라고 써져있는 창"). PlayerInteraction.CurrentTarget을 매 프레임
/// 폴링해서 이름 + "상호작용 - F키" 두 줄을 보여주고, StatusLabel이 있는 대상(예:
/// 활성화 전엔 "비활성화됨"인 보스 제단)이면 세 번째 줄까지 보여준다.
///
/// F를 눌렀을 때(PlayerInteraction.InteractionSucceeded/Denied) 안내창 배경이
/// 초록/빨강으로 잠깐 점등한다(2026-08-18 사용자 요청: "상호작용 불가능한 상태에서
/// 상호작용을 누르면 ... 붉은색으로 점등하고, 가능한 상황에서 누르면 ... 초록색으로
/// 점등해") — SheetMusicPanel/RhythmRing의 콤보 성공/실패 플래시와 같은 Tween 방식.
/// </summary>
public partial class InteractionPrompt : Control
{
    [Export] public float OffsetX = 36f;
    [Export] public float BoxWidth = 220f;
    [Export] public float LineHeight = 20f;
    [Export] public float BoxPadding = 10f;
    [Export] public int NameFontSize = 16;
    [Export] public int PromptFontSize = 14;
    [Export] public Color BorderColor = new(1f, 1f, 1f, 0.5f);
    [Export] public Color BackgroundColor = new(0f, 0f, 0f, 0.6f);
    [Export] public Color NameColor = Colors.White;
    [Export] public Color PromptColor = new(0.85f, 0.85f, 0.85f, 1f);
    [Export] public Color StatusEnabledColor = new(0.55f, 0.95f, 0.6f, 1f);
    [Export] public Color StatusDisabledColor = new(0.95f, 0.4f, 0.4f, 1f);
    [Export] public Color SuccessFlashColor = new(0.35f, 0.95f, 0.45f, 0.55f);
    [Export] public Color DeniedFlashColor = new(0.95f, 0.25f, 0.25f, 0.55f);
    [Export] public float FlashDuration = 0.35f;

    private PlayerInteraction _interaction = null!;
    private float _flashAlpha;
    private Color _flashColor;
    private Tween? _flashTween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _interaction = GetNode<PlayerInteraction>("%Interaction");
        _interaction.InteractionSucceeded += () => Flash(SuccessFlashColor);
        _interaction.InteractionDenied += () => Flash(DeniedFlashColor);
    }

    private void Flash(Color color)
    {
        _flashColor = color;
        _flashTween?.Kill();
        SetFlashAlpha(1f);
        _flashTween = CreateTween();
        _flashTween.TweenMethod(Callable.From<float>(SetFlashAlpha), 1f, 0f, FlashDuration);
    }

    private void SetFlashAlpha(float alpha)
    {
        _flashAlpha = alpha;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        QueueRedraw();
    }

    public override void _Draw()
    {
        var target = _interaction.CurrentTarget;
        if (target is null && _flashAlpha <= 0f)
            return;

        string? statusLabel = target?.StatusLabel;
        int lineCount = target is null ? 2 : (statusLabel is null ? 2 : 3);
        float boxHeight = BoxPadding * 2f + LineHeight * lineCount;

        Vector2 center = Size / 2f;
        Vector2 boxPos = new(center.X + OffsetX, center.Y - boxHeight / 2f);
        var rect = new Rect2(boxPos, new Vector2(BoxWidth, boxHeight));

        DrawRect(rect, BackgroundColor, true);
        if (_flashAlpha > 0f)
            DrawRect(rect, _flashColor with { A = _flashColor.A * _flashAlpha }, true);
        DrawRect(rect, BorderColor, false, 1.5f);

        if (target is null)
            return; // 조준 대상 없이 플래시 잔광만 남은 경우 — 텍스트 없이 박스만.

        Font font = ThemeDB.FallbackFont;
        float x = boxPos.X + BoxPadding;
        float y = boxPos.Y + BoxPadding + LineHeight * 0.75f;

        DrawString(font, new Vector2(x, y), target.InteractionName, HorizontalAlignment.Left, -1f, NameFontSize, NameColor);
        y += LineHeight;
        DrawString(font, new Vector2(x, y), "상호작용 - F키", HorizontalAlignment.Left, -1f, PromptFontSize, PromptColor);

        if (statusLabel is null)
            return;

        y += LineHeight;
        Color statusColor = target.CanInteract ? StatusEnabledColor : StatusDisabledColor;
        DrawString(font, new Vector2(x, y), statusLabel, HorizontalAlignment.Left, -1f, PromptFontSize, statusColor);
    }
}
