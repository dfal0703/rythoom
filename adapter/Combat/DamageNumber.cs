using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 피격 시 떠오르는 데미지 숫자. DamageNumberSpawner가 인스턴스화 직후 Configure로
/// 값/원소를 넣어준다 — Projectile과 같은 패턴("스폰 시점에 값 미리 계산해서 넘김").
/// 위로 떠오르며 페이드아웃하다 스스로 사라진다.
/// </summary>
public partial class DamageNumber : Node3D
{
    [Export] public NodePath LabelPath = "Label3D";
    [Export] public float RiseDistance = 0.9f;
    [Export] public float Duration = 0.7f;

    public double Amount { get; private set; }
    public string ElementId { get; private set; } = "";

    public void Configure(double amount, string elementId)
    {
        Amount = amount;
        ElementId = elementId;
    }

    public override void _Ready()
    {
        var label = GetNode<Label3D>(LabelPath);
        label.Text = Mathf.RoundToInt((float)Amount).ToString();
        label.Modulate = ElementColor.For(ElementId);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(this, "position:y", Position.Y + RiseDistance, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(label, "modulate:a", 0f, Duration * 0.6f)
            .SetDelay(Duration * 0.4f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(QueueFree)).SetDelay(Duration);
    }
}
