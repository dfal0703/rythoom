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
/// 경사를 우회하려다 오히려 부자연스럽게 도는 문제가 있어 제거했다(2026-08-13) —
/// 이제 매 프레임 플레이어를 향해 직선으로만 이동하고, 지형 경사는 아예 신경 쓰지
/// 않는다(TerrainHeightField로 자기 위치의 지면 높이를 매 프레임 직접 스냅). 대신
/// CollisionMask에서 지형(레이어 2, ProceduralArena.BuildTerrain 참고)을 빼서 물리적으로도
/// 지형과 충돌하지 않게 했고, 장애물/경계벽(레이어 1)에는 그대로 막힌다 — MoveAndSlide가
/// 그 충돌을 자연스럽게 처리한다. CharacterBody3D인 이유: Projectile/TickDamageEffect의
/// 피격 판정(Area3D가 PhysicsBody3D를 감지)에 걸리려면 StaticBody가 아니라 실제로
/// 움직이는 바디여야 하고, 장애물과도 자연스럽게 충돌해야 하기 때문.
/// </summary>
public partial class Enemy : CharacterBody3D, IDamageable
{
    [Export] public NodePath IconPath = "Icon";
    [Export] public float SquashDuration = 0.06f;
    [Export] public float RecoverDuration = 0.24f;

    /// <summary>목표(플레이어)와 이 거리보다 가까워지면 멈춘다 — 0으로 두면 정확히 그
    /// 지점을 못 맞혀서 제자리에서 미세하게 떨림이 생길 수 있어 어느 정도 여유를 둔다.</summary>
    [Export] public float StopDistance = 0.6f;

    /// <summary>지면 위로 띄우는 높이 — CapsuleShape 절반 높이(0.9)와 맞춰서 캡슐 바닥이
    /// 지면에 닿게 한다. EnemySpawner.SpawnGroundOffset과 같은 값으로 유지할 것.</summary>
    [Export] public float GroundOffset = 0.9f;

    private Vector3 _baseScale;
    private Tween? _hitTween;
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
        SetupIcon();
        _baseScale = Scale;
        // 레이어 1(장애물/경계벽)만 남기고 레이어 2(지형 Floor)는 뺀다 — 지형과는 충돌하지
        // 않고 경사를 무시한 채 GroundOffset 스냅으로만 지면을 따라간다.
        CollisionMask = 1;
    }

    private void SetupIcon()
    {
        if (!HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
            return;

        icon.Texture = PlaceholderSprite.SquareTexture;
        icon.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        icon.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        icon.Shaded = false;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_dead || _heightField is null || _target is null)
            return;

        Vector3 toTarget = _target.GlobalPosition - GlobalPosition;
        toTarget.Y = 0f;

        Vector3 velocity = Velocity;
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
        velocity.Y = 0f;
        Velocity = velocity;
        MoveAndSlide();

        // 지형과는 물리적으로 충돌하지 않으므로(CollisionMask에서 제외) 경사를 신경 쓰지
        // 않고 지면 높이를 따라가되, 순간이동처럼 보이지 않도록 MoveSpeed와 같은 속도로
        // 서서히 높이를 맞춰간다 — 걸어서 오르내리는 것처럼 보이게 하는 핵심.
        Vector3 pos = GlobalPosition;
        float targetY = (float)_heightField.SampleHeight(pos.X, pos.Z) + GroundOffset;
        pos.Y = Mathf.MoveToward(pos.Y, targetY, (float)_definition.MoveSpeed * (float)delta);
        GlobalPosition = pos;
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

        PlayHitSquash();
    }

    private void Die()
    {
        _dead = true;
        GD.Print($"[Enemy] {_definition.DisplayName} 처치됨");
        QueueFree();
    }

    private void PlayHitSquash()
    {
        _hitTween?.Kill();
        Vector3 squashed = new(_baseScale.X * 1.25f, _baseScale.Y * 0.7f, _baseScale.Z * 1.25f);

        _hitTween = CreateTween();
        _hitTween.TweenProperty(this, "scale", squashed, SquashDuration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _hitTween.TweenProperty(this, "scale", _baseScale, RecoverDuration)
            .SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
    }
}
