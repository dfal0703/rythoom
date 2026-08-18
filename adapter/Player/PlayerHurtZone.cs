using Godot;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.Player;

/// <summary>
/// "monster" 그룹 유닛과 몸으로 부딪히면 접촉 데미지를 준다(2026-08-18 사용자
/// 요청: "몬스터 유형의 유닛과 충돌시 ... 플레이어 체력 5 달게 해줘"). 데미지 양은
/// 더 이상 고정값이 아니라 부딪힌 몬스터가 IContactDamageSource로 알려주는 값을
/// 그대로 쓴다(2026-08-18 재수정 — "재앙의 군단" 몬스터가 기존 몬스터의 4배
/// 데미지를 가져야 해서, Enemy 종류마다 다른 값을 낼 수 있어야 했다).
///
/// 재수정(2026-08-18, "피격이 작동 되었다가 안되었다가 함"): 처음엔 Player 본체의
/// 솔리드 콜리전(CapsuleShape3D_1, radius 0.4)을 이 Area3D도 그대로 재사용했는데,
/// 그게 원인이었다 — 몬스터도 Player와 같은 물리 레이어에서 서로 부딪히는
/// CharacterBody3D라, MoveAndSlide가 둘의 "솔리드" 몸체끼리는 실제로 겹치지
/// 않도록(맞닿는 표면에서 멈추도록) 매 프레임 밀어낸다. 그 결과 몬스터는 딱 그
/// 경계선 근처에서만 서성이는데, 감지용 Area3D가 그 솔리드 콜리전과 정확히 같은
/// 크기라 "겹침 판정"의 경계선도 똑같은 그 자리였다 — 그래서 프레임마다의 미세한
/// 위치 흔들림(MoveAndSlide 보정, 뜬 언덕 오르기 로직 등)에 따라 겹침이 잡혔다 안
/// 잡혔다 했다. 지금은 이 Area3D 전용으로 더 큰 콜리전(CapsuleShape3D_2, radius
/// 0.7)을 따로 둬서, 몬스터가 솔리드 몸체 경계에 붙어 있기만 하면(물리적으로
/// 항상 그 상태) 이 더 넓은 감지 범위 안쪽에 여유 있게 들어와 있도록 했다 —
/// 겹침 판정 경계와 물리적 충돌 경계를 분리한 것.
///
/// TickDamageEffect(스킬 이펙트의 틱 데미지)와 같은 방식 — GetOverlappingBodies를
/// 주기적으로 훑는다 — 을 쓰되, BodyEntered 대신 이렇게 하는 이유는 몬스터가 계속
/// 붙어서 밀고 있는 동안(겹침이 끊기지 않는 동안)에도 ContactTickInterval마다
/// 계속 데미지가 들어가야 하기 때문(한 번 닿았다고 그 이후로 무적이면 안 됨).</summary>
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
