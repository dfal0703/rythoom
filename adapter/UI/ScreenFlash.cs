using Godot;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 몬스터와 접촉해 데미지를 받으면(PlayerHealth.Damaged) 화면 전체가 빨갛게 잠깐
/// 점등한다(2026-08-18 사용자 요청: "몬스터 유형의 유닛과 충돌시 화면이 빨간색으로
/// 점등"). PlayerHurtZone은 이 UI를 전혀 모르고 PlayerHealth.TakeDamage만
/// 부르므로, 나중에 다른 피해원이 생겨도(예: 보스 공격) PlayerHealth를 거치기만
/// 하면 자동으로 화면이 번쩍인다.
/// </summary>
public partial class ScreenFlash : Control
{
    [Export] public Color FlashColor = new(0.9f, 0.05f, 0.05f, 0.45f);
    [Export] public float FlashDuration = 0.3f;

    private PlayerHealth _health = null!;
    private float _alpha;
    private Tween? _tween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _health = GetNode<PlayerHealth>("%Health");
        _health.Damaged += OnDamaged;
    }

    public override void _ExitTree()
    {
        _health.Damaged -= OnDamaged;
    }

    private void OnDamaged(double amount)
    {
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
        DrawRect(new Rect2(Vector2.Zero, Size), FlashColor with { A = FlashColor.A * _alpha }, true);
    }
}
