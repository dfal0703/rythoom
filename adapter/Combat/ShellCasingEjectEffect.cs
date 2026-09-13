using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 발사 순간 총열 오른쪽으로 튕겨나가는 빈 탄피 — Launch로 받은 초기 속도/각속도를
/// Projectile과 같은 "_PhysicsProcess로 직접 적분" 패턴으로 매 프레임 누적하되,
/// 중력을 계속 더해 포물선으로 떨어지게 하고 계속 회전(텀블링)시킨다. 수명
/// (Lifetime)이 다하면 알파를 서서히 낮춰 자연스럽게 사라진 뒤 스스로 QueueFree —
/// 갑자기 사라지지 않도록 ShockwaveEffect와 같은 페이드아웃 방식을 쓴다.
/// </summary>
public partial class ShellCasingEjectEffect : Node3D
{
    [Export] public NodePath HullPath = "Hull";
    [Export] public NodePath BasePath = "Hull/Base";
    [Export] public float GravityAcceleration = 9.8f;
    [Export] public float Lifetime = 0.7f;
    [Export] public float FadeSeconds = 0.35f;

    private Vector3 _velocity;
    private Vector3 _angularVelocityDegrees;
    private float _elapsed;
    private bool _fading;

    public void Launch(Vector3 velocity, Vector3 angularVelocityDegrees)
    {
        _velocity = velocity;
        _angularVelocityDegrees = angularVelocityDegrees;
    }

    public override void _Ready()
    {
        // 공유 리소스(.tscn의 SubResource)를 그대로 건드리면 같은 씬의 다른
        // 탄피/재장전용 셸까지 같이 흐려져 버리므로 복제해서 이 인스턴스 전용으로
        // 쓴다(ShockwaveEffect와 같은 이유).
        DuplicateMaterial(HullPath);
        DuplicateMaterial(BasePath);
    }

    private static void DuplicateMaterial(MeshInstance3D mesh)
    {
        if (mesh.GetSurfaceOverrideMaterial(0) is StandardMaterial3D material)
            mesh.SetSurfaceOverrideMaterial(0, (StandardMaterial3D)material.Duplicate());
    }

    private void DuplicateMaterial(NodePath path)
    {
        if (GetNodeOrNull<MeshInstance3D>(path) is MeshInstance3D mesh)
            DuplicateMaterial(mesh);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;

        _velocity.Y -= GravityAcceleration * dt;
        GlobalPosition += _velocity * dt;
        RotationDegrees += _angularVelocityDegrees * dt;

        if (!_fading && _elapsed >= Lifetime)
        {
            _fading = true;
            StartFade();
        }
    }

    private void StartFade()
    {
        var tween = CreateTween();
        tween.SetParallel(true);
        FadeOut(tween, HullPath);
        FadeOut(tween, BasePath);
        tween.Chain().TweenCallback(Callable.From(QueueFree));
    }

    private void FadeOut(Tween tween, NodePath path)
    {
        if (GetNodeOrNull<MeshInstance3D>(path)?.GetSurfaceOverrideMaterial(0) is not StandardMaterial3D material)
            return;
        tween.TweenProperty(material, "albedo_color:a", 0f, FadeSeconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
    }
}
