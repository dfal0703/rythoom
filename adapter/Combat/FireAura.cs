using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 불꽃 오라 스킬 이펙트. 시전자(FpsController)의 자식으로 붙어서 이동을 그대로
/// 따라다니며 천천히 자전한다. 시전자 자신은 부모 노드이므로 틱 데미지 대상에서
/// 제외(ShouldDamage). 나머지 틱 로직은 TickDamageEffect 공통 골격 그대로.
/// </summary>
public partial class FireAura : TickDamageEffect
{
    [Export] public float SpinSpeed = 1.5f;

    public override void _Process(double delta)
    {
        RotateY((float)delta * SpinSpeed);
    }

    protected override bool ShouldDamage(Node3D body) => body != GetParent();
}
