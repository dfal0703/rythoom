using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 화면 하단의 경험치 바 + 현재 레벨. HealthBar처럼 값이 실제로 바뀔 때만
/// GameManager.ExperienceChanged에 반응해 다시 그린다. 전투 중(GameFlowState.Combat)에만 그려지고
/// 로비에서는 아무것도 그리지 않는다 — 전투 진입 시 ResetBattleObjective가 신호를 한 번 보내
/// 상태가 전투로 바뀐 뒤의 첫 화면이 그려진다.
/// </summary>
public partial class ExperienceBar : Control
{
    [Export] public float BarHeight = 8f;
    [Export] public Color BackgroundColor = new(0f, 0f, 0f, 0.45f);
    [Export] public Color FillColor = new(0.35f, 0.8f, 0.45f, 0.9f);
    [Export] public Color BorderColor = new(1f, 1f, 1f, 0.4f);
    [Export] public float BorderWidth = 1f;
    [Export] public int FontSize = 15;
    [Export] public Color TextColor = Colors.White;
    [Export] public float LabelMarginLeft = 16f;
    [Export] public float LabelGap = 5f;

    private GameManager _gameManager = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.ExperienceChanged += QueueRedraw;
        QueueRedraw();
    }

    public override void _ExitTree()
    {
        _gameManager.ExperienceChanged -= QueueRedraw;
    }

    public override void _Draw()
    {
        if (_gameManager.CurrentState != GameFlowState.Combat)
            return;

        var progression = _gameManager.Progression;
        var bar = new Rect2(0f, Size.Y - BarHeight, Size.X, BarHeight);
        DrawRect(bar, BackgroundColor, true);

        double ratio = progression.ExperienceToNext > 0.0
            ? Mathf.Clamp(progression.Experience / progression.ExperienceToNext, 0.0, 1.0)
            : 0.0;
        float filledWidth = Size.X * (float)ratio;
        if (filledWidth > 0f)
            DrawRect(new Rect2(bar.Position, new Vector2(filledWidth, BarHeight)), FillColor, true);

        DrawRect(bar, BorderColor, false, BorderWidth);

        DrawString(ThemeDB.FallbackFont, new Vector2(LabelMarginLeft, bar.Position.Y - LabelGap),
            $"Lv {progression.Level}", HorizontalAlignment.Left, -1f, FontSize, TextColor);
    }
}
