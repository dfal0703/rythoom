using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 화염 토네이도 스킬 이펙트. 조준선이 바닥과 맞닿는 지점에 원뿔형으로 Duration(2초)
/// 동안 나타났다 사라지고, 그동안 TickInterval(0.4초) 간격으로 반경 안에 있는
/// IDamageable 전부에게 틱 데미지를 준다. PlayerCombat이 인스턴스화 직후 Configure로
/// 틱당 데미지를 넣어준다 — Projectile과 같은 패턴("발사 시점에 데미지 미리 계산").
/// </summary>
public partial class FireTornado : Area3D
{
    [Export] public float Duration = 2f;
    [Export] public float TickInterval = 0.4f;

    private double _damagePerTick;
    private string _elementId = "fire";
    private float _elapsed;
    private float _tickTimer;

    public void Configure(double damagePerTick, string elementId)
    {
        _damagePerTick = damagePerTick;
        _elementId = elementId;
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
            if (body is IDamageable target)
                target.TakeDamage(_damagePerTick, _elementId);
        }
    }
}
