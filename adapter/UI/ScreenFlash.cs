using Godot;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 피해를 받으면(PlayerHealth.Damaged) 화면 전체가 빨갛게 잠깐 점등한다. 피해원과
/// 무관하게 PlayerHealth.Damaged 하나만 구독하므로 어떤 피해원이 추가돼도 자동으로
/// 동작한다. 회피 확률로 피해를 피하면(PlayerHealth.Dodged) 같은 방식으로 화면이 잠깐 푸르게 점등하고, 중독
/// 상태인 동안(PlayerHealth.PoisonChanged)은 화면 가장자리가 초록빛으로 숨 쉬듯 물든다.
/// </summary>
public partial class ScreenFlash : Control
{
    [Export] public Color FlashColor = new(0.9f, 0.05f, 0.05f, 0.45f);
    [Export] public Color DodgeFlashColor = new(0.3f, 0.7f, 1f, 0.25f);
    [Export] public float FlashDuration = 0.3f;

    private PlayerHealth _health = null!;
    private float _alpha;
    private Color _currentColor;
    private bool _poisoned;
    private float _poisonPhase;
    private Tween? _tween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _health = GetNode<PlayerHealth>("%Health");
        _currentColor = FlashColor;
        _health.Damaged += OnDamaged;
        _health.Dodged += OnDodged;
        _health.PoisonChanged += OnPoisonChanged;
    }

    public override void _ExitTree()
    {
        _health.Damaged -= OnDamaged;
        _health.Dodged -= OnDodged;
        _health.PoisonChanged -= OnPoisonChanged;
    }

    private void OnPoisonChanged(bool poisoned)
    {
        _poisoned = poisoned;
        QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (!_poisoned)
            return;

        _poisonPhase += (float)delta * 3f;
        QueueRedraw();
    }

    private void OnDodged() => Flash(DodgeFlashColor);

    private void OnDamaged(double amount) => Flash(FlashColor);

    private void Flash(Color color)
    {
        _currentColor = color;
        _tween?.Kill();
        SetAlpha(1f);
        _tween = CreateTween();
        _tween.TweenMethod(Callable.From<float>(SetAlpha), 1f, 0f, FlashDuration);
    }

    private void SetAlpha(float alpha)
    {
        _alpha = alpha;
        QueueRedraw();
    }

    /// <summary>중독 중 화면 가장자리에 겹쳐 그리는 초록 띠의 수 — 안쪽으로 갈수록 옅어진다.</summary>
    private const int PoisonEdgeBands = 14;

    public override void _Draw()
    {
        if (_poisoned)
            DrawPoisonEdge();

        if (_alpha <= 0f)
            return;
        DrawRect(new Rect2(Vector2.Zero, Size), _currentColor with { A = _currentColor.A * _alpha }, true);
    }

    private void DrawPoisonEdge()
    {
        float pulse = 0.75f + 0.25f * Mathf.Sin(_poisonPhase);
        float band = Mathf.Min(Size.X, Size.Y) * 0.06f;
        for (int i = 0; i < PoisonEdgeBands; i++)
        {
            var color = new Color(0.25f, 0.8f, 0.2f, 0.035f * pulse);
            float inset = i * band * 0.28f;
            DrawRect(new Rect2(0f, inset, Size.X, band), color, true);
            DrawRect(new Rect2(0f, Size.Y - inset - band, Size.X, band), color, true);
            DrawRect(new Rect2(inset, 0f, band, Size.Y), color, true);
            DrawRect(new Rect2(Size.X - inset - band, 0f, band, Size.Y), color, true);
        }
    }
}
