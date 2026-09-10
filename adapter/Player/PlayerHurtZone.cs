using Godot;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.Player;

/// <summary>"monster" 그룹 유닛과 접촉 중이면 ContactTickInterval마다 반복 데미지를
/// 준다 — 데미지 양은 부딪힌 몬스터가 IContactDamageSource로 알려주는 값을 그대로
/// 쓴다(Enemy 종류별로 다른 값 가능). GetOverlappingBodies를 폴링하는 이유는
/// BodyEntered와 달리 계속 붙어 있는 동안 반복 데미지가 필요해서다. 감지용
/// 콜리전(CapsuleShape3D_2, radius 0.7)은 플레이어 솔리드 바디(radius 0.4)보다
/// 한 단계 크게 잡아서 겹침 판정 경계와 물리적 충돌 경계를 분리한다 — 같은
/// 크기였다면 MoveAndSlide가 두 솔리드 바디를 경계선에서 밀어내는 보정 때문에
/// 겹침 판정이 프레임마다 깜빡였다.</summary>
public partial class PlayerHurtZone : Area3D
{
    [Export] public float ContactTickInterval = 1.0f;

    private PlayerHealth _health = null!;
    private float _cooldown;

    public override void _Ready()
    {
        _health = GetNode<PlayerHealth>("%Health");
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_cooldown > 0f)
        {
            _cooldown -= (float)delta;
            return;
        }

        foreach (Node3D body in GetOverlappingBodies())
        {
            if (body is not IContactDamageSource source || !body.IsInGroup("monster"))
                continue;

            _health.TakeDamage(source.ContactDamage);
            _cooldown = ContactTickInterval;
            return;
        }
    }
}
