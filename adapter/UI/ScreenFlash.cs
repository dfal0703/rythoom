using Godot;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 피해를 받으면(PlayerHealth.Damaged) 화면 전체가 빨갛게 잠깐 점등한다. 피해원과
/// 무관하게 PlayerHealth.Damaged 하나만 구독하므로 어떤 피해원이 추가돼도 자동으로
/// 동작한다. 회피 확률로 피해를 피하면(PlayerHealth.Dodged) 같은 방식으로 화면이 잠깐 푸르게 점등한다.
/// </summary>
public partial class ScreenFlash : Control
{
    [Export] public Color FlashColor = new(0.9f, 0.05f, 0.05f, 0.45f);
    [Export] public Color DodgeFlashColor = new(0.3f, 0.7f, 1f, 0.25f);
    [Export] public float FlashDuration = 0.3f;

    private PlayerHealth _health = null!;
    private float _alpha;
    private Color _currentColor;
    private Tween? _tween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _health = GetNode<PlayerHealth>("%Health");
        _currentColor = FlashColor;
        _health.Damaged += OnDamaged;
        _health.Dodged += OnDodged;
    }

    public override void _ExitTree()
    {
        _health.Damaged -= OnDamaged;
        _health.Dodged -= OnDodged;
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

    public override void _Draw()
    {
        if (_alpha <= 0f)
            return;
        DrawRect(new Rect2(Vector2.Zero, Size), _currentColor with { A = _currentColor.A * _alpha }, true);
    }
}
