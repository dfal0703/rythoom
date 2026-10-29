using Godot;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 플레이어 체력바 — 좌상단, 악보(SheetMusicPanel) 바로 위. BuffBar/
/// BattleObjectiveHud와 달리 실시간 카운트다운이 아니라 체력이 실제로 바뀔 때만
/// 값이 변하므로, 매 프레임 QueueRedraw 대신 PlayerHealth.HealthChanged 시그널에만
/// 반응한다(SheetMusicPanel과 같은 이벤트 기반 패턴).
/// </summary>
public partial class HealthBar : Control
{
    [Export] public float BarWidth = 270f;
    [Export] public float BarHeight = 22f;
    [Export] public Color BackgroundColor = new(0f, 0f, 0f, 0.45f);
    [Export] public Color FillColor = new(0.85f, 0.2f, 0.2f, 0.9f);
    [Export] public Color ShieldColor = new(0.4f, 0.75f, 1f, 0.95f);
    [Export] public float ShieldStripHeight = 6f;
    [Export] public Color BorderColor = new(1f, 1f, 1f, 0.5f);
    [Export] public float BorderWidth = 1.25f;
    [Export] public int FontSize = 14;
    [Export] public Color TextColor = Colors.White;

    private PlayerHealth _health = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _health = GetNode<PlayerHealth>("%Health");
        _health.HealthChanged += OnHealthChanged;
        QueueRedraw(); // 초기 상태(만피)를 반영해 한 번은 그려둔다.
    }

    public override void _ExitTree()
    {
        _health.HealthChanged -= OnHealthChanged;
    }

    private void OnHealthChanged(double current, double max) => QueueRedraw();

    public override void _Draw()
    {
        var rect = new Rect2(Vector2.Zero, new Vector2(BarWidth, BarHeight));
        DrawRect(rect, BackgroundColor, true);

        double ratio = _health.MaxHealth > 0.0 ? _health.CurrentHealth / _health.MaxHealth : 0.0;
        float filledWidth = BarWidth * (float)ratio;
        if (filledWidth > 0f)
            DrawRect(new Rect2(rect.Position, new Vector2(filledWidth, BarHeight)), FillColor, true);

        // 보호막이 있으면 막대 아래쪽에 파란 띠로 남은 비율을 겹쳐 그린다.
        if (_health.Shield > 0.0 && _health.MaxShield > 0.0)
        {
            float shieldRatio = Mathf.Clamp((float)(_health.Shield / _health.MaxShield), 0f, 1f);
            DrawRect(new Rect2(rect.Position.X, rect.End.Y - ShieldStripHeight, BarWidth * shieldRatio, ShieldStripHeight), ShieldColor, true);
        }

        DrawRect(rect, BorderColor, false, BorderWidth);

        string label = _health.Shield > 0.0
            ? $"{_health.CurrentHealth:0} / {_health.MaxHealth:0}  (+{_health.Shield:0})"
            : $"{_health.CurrentHealth:0} / {_health.MaxHealth:0}";
        Font font = ThemeDB.FallbackFont;
        Vector2 textSize = font.GetStringSize(label, HorizontalAlignment.Left, -1f, FontSize);
        Vector2 textPos = new(
            rect.Position.X + (BarWidth - textSize.X) / 2f,
            rect.Position.Y + (BarHeight + textSize.Y * 0.7f) / 2f);
        DrawString(font, textPos, label, HorizontalAlignment.Left, -1f, FontSize, TextColor);
    }
}
