using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 폭발 시 잠깐 커졌다 사라지는 구형 플래시 이펙트(2026-08-14 사용자 요청: "폭발하는
/// 이펙트도 있었으면 좋겠어") — HitSquashEffect처럼 Tween 하나로 표현한다(별도
/// 파티클 시스템 없이). ShotgunMine.Detonate가 폭발 위치에 스폰하고 SetRadius로
/// 실제 폭발 반경만큼 크기를 맞춘 뒤 바로 손을 뗀다(자기 스스로 사라짐).
/// </summary>
public partial class ExplosionEffect : Node3D
{
    [Export] public float Duration = 0.3f;
    [Export] public NodePath MeshPath = "Mesh";

    private float _radius = 1f;

    public void SetRadius(float radius) => _radius = radius;

    public override void _Ready()
    {
        if (!HasNode(MeshPath) || GetNode(MeshPath) is not MeshInstance3D mesh || mesh.MaterialOverride is null)
        {
            QueueFree();
            return;
        }

        // 공유 리소스(.tscn의 SubResource)를 그대로 건드리면 같은 씬의 다른 인스턴스
        // 색까지 같이 바뀌어버리므로 복제해서 이 인스턴스 전용으로 쓴다.
        var material = (StandardMaterial3D)mesh.MaterialOverride.Duplicate();
        mesh.MaterialOverride = material;

        mesh.Scale = Vector3.Zero;

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(mesh, "scale", Vector3.One * _radius, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(material, "albedo_color:a", 0f, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(QueueFree)).SetDelay(Duration);
    }
}
