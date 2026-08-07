using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// Duration 동안 존재하면서 TickInterval 간격으로 반경 안 IDamageable 전부에게
/// 틱 데미지를 주는 스킬 이펙트의 공통 골격. FireTornado/FireAura가 상속 —
/// 둘 다 시각/부착 방식만 다르고 틱 타이머·데미지 루프는 동일해서 여기로 뺐다.
/// PlayerCombat이 인스턴스화 직후 Configure로 틱당 데미지를 넣어준다 —
/// Projectile과 같은 패턴("발사 시점에 데미지 미리 계산").
/// </summary>
public abstract partial class TickDamageEffect : Area3D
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

    /// <summary>기본은 겹치는 모든 몸체가 대상. 시전자 자신처럼 제외해야 할 몸체가
    /// 있으면(예: 시전자에게 붙어 다니는 오라) 오버라이드.</summary>
    protected virtual bool ShouldDamage(Node3D body) => true;

    private void DealTickDamage()
    {
        foreach (var body in GetOverlappingBodies())
        {
            if (ShouldDamage(body) && body is IDamageable target)
                target.TakeDamage(_damagePerTick, _elementId);
        }
    }
}
