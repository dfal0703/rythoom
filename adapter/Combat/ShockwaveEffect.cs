using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// "충격탄" 스킬(shotgun_impact, 2026-08-14 사용자 요청: "발사시 충격파가 퍼지는
/// 이펙트 만들어줘") 발사 순간 플레이어 위치에 스폰하는, 바깥으로 퍼지며 사라지는
/// 고리 모양 플래시 — ExplosionEffect(폭발용 구형 플래시)와 같은 Tween 하나짜리
/// 구조를 그대로 재사용하되, 메시가 구가 아니라 바닥에 눕힌 고리(TorusMesh)라 실제
/// 충격파처럼 옆으로 넓게 퍼지는 모양이 된다. SkillCaster.ActivateShotgunImpact가
/// 발사 순간 스폰하고 SetRadius로 크기를 맞춘 뒤 바로 손을 뗀다(자기 스스로 사라짐).
/// </summary>
public partial class ShockwaveEffect : Node3D
{
    [Export] public float Duration = 0.35f;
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

        // 고리 자체(TorusMesh)는 XZ 평면에 눕혀져 있으므로 X/Z만 키우고 Y(두께)는
        // 그대로 둬서 옆으로만 퍼지는 것처럼 보이게 한다.
        mesh.Scale = new Vector3(0.01f, 1f, 0.01f);

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(mesh, "scale", new Vector3(_radius, 1f, _radius), Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(material, "albedo_color:a", 0f, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(QueueFree)).SetDelay(Duration);
    }
}
