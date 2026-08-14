using Godot;
using Rythoom.Core.Combat;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 오픈 아레나에 스폰되는 적. 피격 반응(스쿼시 애니메이션, 데미지 숫자, damageable
/// 그룹 등록)은 SandbagDummy와 동일한 방식을 그대로 따른다 — 차이는 체력이 있어서
/// 다 닳으면 죽고, 가만히 서 있는 대신 플레이어를 향해 걸어간다는 점.
///
/// 예전엔 ArenaPathGrid(Core.Pathfinding.GridAStar)로 일정 주기마다 플레이어까지의
/// 경로를 다시 찾아 웨이포인트를 따라갔지만(2026-08-12), 지형 고저차 때문에 A*가
/// 경사를 우회하려다 오히려 부자연스럽게 도는 문제가 있어 제거했다(2026-08-13). 이후
/// 한동안은 지형과 물리적으로 아예 충돌하지 않고 TerrainHeightField.SampleHeight로 매
/// 프레임 직접 높이를 스냅하는 방식을 썼는데, "메쉬를 무시하고 움직인다"는 피드백을
/// 계속 받았다.
///
/// **물리 기반 + 이중 안전망(2026-08-13 최종)** — CollisionMask에 지형 레이어를 다시
/// 포함시키고 FloorMaxAngle을 관대하게(기본 85도) 잡아서 실제 지형 메쉬 위를 걷고
/// MoveAndSlide가 경사를 타고 오르내리게 한다. 다만 첫 시도(순수 물리만)를 헤드리스로
/// 몇 초 이상 실제 돌려보니, Jolt가 가파른 콘케이브 트라이메시에서 드물게 바닥 접촉을
/// 완전히 잃고 다시는 안 붙는 채로 끝없이 자유낙하하는 버그가 나왔다(정확한 메커니즘은
/// 시각 디버깅 없이 확정 못했지만, 가파른/얇은 삼각형을 스치는 터널링 계열로 추정) —
/// 그래서 순수 물리 하나만 믿지 않고 안전망을 두 겹 더 둔다:
/// 1) TerminalFallSpeed — Velocity.Y가 이 이하로는 못 내려가게 매 프레임 잘라낸다.
///    is_on_floor()가 false로 잘못 보고되는 동안(실제로는 자리에 붙들려 있는데도)
///    중력이 계속 누적되는 경우가 있어서, 상한이 없으면 방치된 몬스터의 속도가
///    무한정 커져 언젠가 한 프레임 이동 거리(속도×delta)가 지형을 스치듯 뚫고
///    지나갈 만큼 커질 위험이 있다 — 그걸 원천 차단.
/// 2) RecoverIfFallenThroughTerrain — 실제 위치가 그 지점의 진짜 지면 높이
///    (TerrainHeightField.SampleHeight, 지형 메쉬 생성에 쓴 것과 같은 함수라 항상
///    일치)보다 FallRecoveryThreshold 이상 아래로 벌어지면 — 정상적인 물리 상태에서는
///    절대 이렇게까지 벌어질 일이 없으므로(경사를 타고 내려가는 정상 이동도 이
///    함수값을 거의 그대로 따라감) — 즉시 그 지면 높이로 되돌리고 수직 속도를 0으로
///    죽인다.
/// 둘 다 평소엔 전혀 개입하지 않고, 물리가 실패했을 때만 조용히 붙잡아준다. 헤드리스로
/// 15000프레임(약 4분) 실측한 결과, onFloor()가 잘못 false로 보고되는 사례 자체는
/// 여전히 종종 나오지만(전체 샘플의 1~2%) 실제 Y 위치가 지면보다 최대 3.7m 이상
/// 벌어진 적은 없었다(안전망 없이는 -20000m 이상까지 떨어졌었음) — 재시도 시 반드시
/// 헤드리스로 몇 초 이상 onFloor()/속도/위치를 찍어 검증할 것.
///
/// CharacterBody3D인 이유: Projectile/TickDamageEffect의 피격 판정(Area3D가
/// PhysicsBody3D를 감지)에 걸리려면 StaticBody가 아니라 실제로 움직이는 바디여야 하고,
/// 장애물과도 자연스럽게 충돌해야 하기 때문.
/// </summary>
public partial class Enemy : CharacterBody3D, IDamageable
{
    private static readonly Texture2D GoblinTexture = GD.Load<Texture2D>("res://resources/sprite/enemy/goblin_sprite.png");

    [Export] public NodePath IconPath = "Icon";
    [Export] public float SquashDuration = 0.06f;
    [Export] public float RecoverDuration = 0.24f;

    /// <summary>목표(플레이어)와 이 거리보다 가까워지면 멈춘다 — 0으로 두면 정확히 그
    /// 지점을 못 맞혀서 제자리에서 미세하게 떨림이 생길 수 있어 어느 정도 여유를 둔다.</summary>
    [Export] public float StopDistance = 0.6f;

    [Export] public float Gravity = 20f;

    /// <summary>몬스터가 물리적으로 "바닥"(오를 수 있음)으로 취급하는 최대 경사(도).
    /// 플레이어(FpsController.FloorMaxAngleDegrees ≈ 36.87도)보다 훨씬 관대하게 잡아서
    /// 이 게임의 절벽 대부분을 걷어 올린다. 격리된 콘솔 프로젝트로 실측한 결과(2026-08-13,
    /// TerrainHeightField.QuadTriangleSlopes 기준 실제 삼각형 경사, 15개 시드) 기본 설정
    /// (HeightStep=3)에서 최악의 경우 약 69.9도까지 나왔다 — 단순히 "청크 경계 하나당
    /// 높이차/TerrainStep"으로 추정하면 약 56도지만, 지형 메쉬가 항상 대각선(p00-p11)
    /// 으로 갈라지는 체커보드 패턴 때문에 실제로는 그보다 훨씬 가팔라질 수 있다는 게
    /// 이미 문서화된 교훈이라(TerrainHeightField 클래스 주석), 여유를 넉넉히 둬야 한다.
    /// HeightStep=4에서 75.0도, 5에서 78.2도까지 올라갔으므로, HeightStep이나
    /// MaxAdjacentTierJump를 키우면 이 값도 같이 올릴 것 — 안 그러면 몬스터가 절벽
    /// 아래에서 못 올라오고 막힌다.</summary>
    [Export] public float FloorMaxAngleDegrees = 85f;

    /// <summary>지면 위로 띄우는 높이 — CapsuleShape 절반 높이(0.9)와 맞춰서 캡슐 바닥이
    /// 지면에 닿게 한다. EnemySpawner.SpawnGroundOffset과 같은 값으로 유지할 것. 낙하
    /// 안전망(FallRecoveryThreshold)이 복구할 때 이 오프셋만큼 지면 위로 되돌린다.</summary>
    [Export] public float GroundOffset = 0.9f;

    /// <summary>Velocity.Y가 이보다 더 떨어지지 않게 매 프레임 잘라낸다 — 헤드리스
    /// 실측(2026-08-13)으로 발견한 부작용 방지용: is_on_floor()가 false로 잘못 보고되는
    /// 동안에도(실제로는 위치가 지면에 붙들려 있는데) 매 프레임 중력이 계속 누적되는
    /// 경우가 있어서, 아무 상한 없이 두면 오래 방치된 몬스터의 속도가 수백~수천 m/s까지
    /// 무한정 커질 수 있다 — 위치 자체는 FallRecoveryThreshold가 매 프레임 계속
    /// 바로잡아 안 보이지만, 그 속도가 언젠가 한 프레임 만에 지형을 스치듯 뚫고 지나갈
    /// 만큼(거리 = 속도 × delta) 커지는 걸 막기 위한 이중 안전장치.</summary>
    [Export] public float TerminalFallSpeed = 40f;

    /// <summary>실제 위치가 그 지점의 진짜 지면 높이보다 이만큼(m) 아래로 벌어지면 물리가
    /// 실패했다고 보고 즉시 지면으로 복구한다 — 절벽 하나 높이(기본 HeightStep=3m) 근처로
    /// 잡아서, 정상적인 경사 이동(항상 실제 지면과 거의 붙어 있음)은 절대 건드리지 않고
    /// Jolt가 바닥 접촉을 완전히 잃고 자유낙하하는 버그만 빠르게(0.5~0.6초 안) 잡는다.</summary>
    [Export] public float FallRecoveryThreshold = 2.5f;

    private HitSquashEffect _hitSquash = null!;
    private EnemyDefinition _definition = new("enemy", "Enemy", 30.0, 2.0);
    private double _health;
    private bool _dead;

    private TerrainHeightField? _heightField;
    private Node3D? _target;

    public void Configure(EnemyDefinition definition, TerrainHeightField heightField, Node3D target)
    {
        _definition = definition;
        _health = definition.MaxHealth;
        _heightField = heightField;
        _target = target;
    }

    public override void _Ready()
    {
        AddToGroup("damageable");
        // "충격탄" 스킬(shotgun_impact, 2026-08-14)이 비행 중 몬스터 충돌만 선택적으로
        // 무시하기 위한 그룹 — FpsController.SetMonsterCollisionIgnored 참고. 레이어/
        // 마스크 대신 CharacterBody3D 충돌 예외 목록을 쓰므로 Projectile/ShotgunMine의
        // Area3D 피격 판정(damageable 그룹, 레이어 기반)에는 전혀 영향을 주지 않는다.
        AddToGroup("monster");
        SetupIcon();
        _hitSquash = new HitSquashEffect(this, SquashDuration, RecoverDuration);
        FloorMaxAngle = Mathf.DegToRad(FloorMaxAngleDegrees);
        // 레이어 1(장애물/경계벽) + 레이어 2(지형) — 실제 지형 메쉬와 물리적으로 충돌하며
        // FloorMaxAngle 안에서는 경사를 타고 오른다(player.tscn과 같은 마스크).
        CollisionMask = 3;
    }

    private void SetupIcon()
    {
        if (!HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
            return;
        SpriteBillboard.ApplyTo(icon, GoblinTexture);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_dead || _target is null)
            return;

        Vector3 toTarget = _target.GlobalPosition - GlobalPosition;
        toTarget.Y = 0f;

        Vector3 velocity = Velocity;
        velocity.Y = Mathf.Max(velocity.Y - Gravity * (float)delta, -TerminalFallSpeed);

        if (toTarget.Length() > StopDistance)
        {
            Vector3 direction = toTarget.Normalized();
            velocity.X = direction.X * (float)_definition.MoveSpeed;
            velocity.Z = direction.Z * (float)_definition.MoveSpeed;
        }
        else
        {
            velocity.X = 0f;
            velocity.Z = 0f;
        }

        Velocity = velocity;
        MoveAndSlide();

        RecoverIfFallenThroughTerrain();
    }

    /// <summary>Jolt가 드물게 바닥 접촉을 완전히 잃고 자유낙하하는 버그(2026-08-13 헤드리스
    /// 실측으로 확인)를 잡는 안전망. 정상적인 물리 상태에서는 발동하지 않는다.</summary>
    private void RecoverIfFallenThroughTerrain()
    {
        if (_heightField is null)
            return;

        Vector3 pos = GlobalPosition;
        float groundY = (float)_heightField.SampleHeight(pos.X, pos.Z) + GroundOffset;
        if (groundY - pos.Y <= FallRecoveryThreshold)
            return;

        pos.Y = groundY;
        GlobalPosition = pos;
        Vector3 velocity = Velocity;
        velocity.Y = 0f;
        Velocity = velocity;
    }

    public void TakeDamage(double amount, string elementId)
    {
        if (_dead)
            return;

        _health -= amount;
        DamageNumberSpawner.Spawn(this, GlobalPosition + Vector3.Up * 1.3f, amount, elementId);

        if (_health <= 0)
        {
            Die();
            return;
        }

        _hitSquash.Play();
    }

    private void Die()
    {
        _dead = true;
        GD.Print($"[Enemy] {_definition.DisplayName} 처치됨");
        QueueFree();
    }
}
