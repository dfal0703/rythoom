using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 아이템 "시간 정지"가 발동하는 동안(GameManager.IsTimeStopped) 화면 전체에 차가운 푸른 막을 씌우고, 아래쪽 가운데에
/// 남은 시간을 줄어드는 막대와 숫자로 보여준다. 끝나기 직전 FadeOutSeconds 동안은 막이 옅어진다. 멈춰 있지 않을
/// 때는 아무것도 그리지 않고 다시 그리지도 않는다. 막대는 화면 아래쪽에 둔다(위쪽은 알림 배너 자리다).
/// </summary>
public partial class TimeStopOverlay : Control
{
    [Export] public Color TintColor = new(0.45f, 0.65f, 1f, 0.2f);
    [Export] public float FadeOutSeconds = 0.4f;
    [Export] public float BarWidth = 240f;
    [Export] public float BarHeight = 8f;
    /// <summary>막대 위쪽이 화면 아래 끝에서 이만큼 떨어진 곳에 놓인다.</summary>
    [Export] public float BarBottomOffset = 130f;
    [Export] public int LabelFontSize = 22;
    [Export] public Color BarColor = new(0.7f, 0.85f, 1f, 0.95f);

    private GameManager _gameManager = null!;
    private bool _wasActive;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
    }

    public override void _Process(double delta)
    {
        bool active = _gameManager.IsTimeStopped;
        if (active || _wasActive)
            QueueRedraw();
        _wasActive = active;
    }

    public override void _Draw()
    {
        if (!_gameManager.IsTimeStopped)
            return;

        double remaining = _gameManager.TimeStopRemaining;
        double total = System.Math.Max(_gameManager.TimeStopTotal, 0.0001);
        float fade = FadeOutSeconds > 0f ? Mathf.Clamp((float)(remaining / FadeOutSeconds), 0f, 1f) : 1f;

        DrawRect(new Rect2(Vector2.Zero, Size), TintColor with { A = TintColor.A * fade }, true);

        float left = (Size.X - BarWidth) / 2f;
        float barTop = Size.Y - BarBottomOffset;
        DrawRect(new Rect2(left, barTop, BarWidth, BarHeight), new Color(0f, 0f, 0f, 0.5f * fade), true);
        DrawRect(new Rect2(left, barTop, BarWidth * (float)(remaining / total), BarHeight), BarColor with { A = BarColor.A * fade }, true);

        Font font = ThemeDB.FallbackFont;
        string label = $"시간 정지  {remaining:0.0}";
        Vector2 size = font.GetStringSize(label, HorizontalAlignment.Left, -1f, LabelFontSize);
        DrawString(font, new Vector2((Size.X - size.X) / 2f, barTop - 8f), label, HorizontalAlignment.Left, -1f, LabelFontSize,
            new Color(0.85f, 0.93f, 1f, fade));
    }
}
