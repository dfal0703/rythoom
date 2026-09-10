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
        // AsRelative() 필수 — GlobalPosition은 _Ready 이후(AddChild 다음)에 설정되므로,
        // 여기서 Position.Y를 절대값 기준으로 잡으면 스폰 높이와 무관하게 월드
        // Y=RiseDistance 근처로 튀어버린다. AsRelative()는 트윈 재생 시점(GlobalPosition
        // 설정 후)의 값을 기준으로 삼아 항상 스폰 지점에서 RiseDistance만큼 위로 뜨게 한다.
        tween.TweenProperty(this, "position:y", RiseDistance, Duration)
            .AsRelative()
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(label, "modulate:a", 0f, Duration * 0.6f)
            .SetDelay(Duration * 0.4f)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(QueueFree)).SetDelay(Duration);
    }
}
