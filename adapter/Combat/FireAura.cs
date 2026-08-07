using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 불꽃 오라 스킬 이펙트. 시전자(FpsController)의 자식으로 붙어서 이동을 그대로
/// 따라다니며 Duration(5초) 동안 유지되다 사라진다. FireTornado와 같은 패턴으로
/// TickInterval(0.4초)마다 반경 안의 IDamageable에게 틱 데미지 — 시전자 자신은
/// 부모 노드이므로 GetOverlappingBodies()에서 걸러낸다.
/// </summary>
public partial class FireAura : Area3D
{
    [Export] public float Duration = 5f;
    [Export] public float TickInterval = 0.4f;
    [Export] public float SpinSpeed = 1.5f;

    private double _damagePerTick;
    private string _elementId = "fire";
    private float _elapsed;
    private float _tickTimer;

    public void Configure(double damagePerTick, string elementId)
    {
        _damagePerTick = damagePerTick;
        _elementId = elementId;
    }

    public override void _Process(double delta)
    {
        RotateY((float)delta * SpinSpeed);
    }

    public override void _PhysicsProcess(double delta)
    {
        _elapsed += (float)delta;
        _tickTimer += (float)delta;

        if (_tickTimer >= TickInterval)
        {
            _tickTimer -= TickInterval;
            DealTickDamage();
        }

        if (_elapsed >= Duration)
            QueueFree();
    }

    private void DealTickDamage()
    {
        foreach (var body in GetOverlappingBodies())
        {
            if (body != GetParent() && body is IDamageable target)
                target.TakeDamage(_damagePerTick, _elementId);
        }
    }
}
