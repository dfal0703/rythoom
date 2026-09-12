using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 총구에서 짧게 터져 나오는 섬광 — ExplosionEffect와 같은 Tween 스케일업+페이드
/// 패턴이지만 지속시간이 훨씬 짧고(폭발이 아니라 섬광), 방향성이 있다. 스포너가
/// Basis로 조준 방향을 미리 맞춰서 스폰하므로, 여기서는 그 방향(-Z)으로 뻗는 콘과
/// 중심의 밝은 코어만 애니메이션한다.
/// </summary>
public partial class MuzzleFlashEffect : Node3D
{
    [Export] public float Duration = 0.13f;
    [Export] public NodePath CorePath = "Core";
    [Export] public NodePath ConePath = "Cone";

    public override void _Ready()
    {
        var core = GetNode<MeshInstance3D>(CorePath);
        var cone = GetNode<MeshInstance3D>(ConePath);

        // 공유 리소스(.tscn의 SubResource)를 그대로 건드리면 같은 씬의 다른 인스턴스
        // 색까지 같이 바뀌어버리므로 복제해서 이 인스턴스 전용으로 쓴다.
        var coreMaterial = (StandardMaterial3D)core.MaterialOverride!.Duplicate();
        var coneMaterial = (StandardMaterial3D)cone.MaterialOverride!.Duplicate();
        core.MaterialOverride = coreMaterial;
        cone.MaterialOverride = coneMaterial;

        core.Scale = Vector3.Zero;
        cone.Scale = Vector3.Zero;

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(core, "scale", Vector3.One, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(cone, "scale", Vector3.One, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(coreMaterial, "albedo_color:a", 0f, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenProperty(coneMaterial, "albedo_color:a", 0f, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(QueueFree)).SetDelay(Duration);
    }
}
