using System.Collections.Generic;
using Godot;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 오픈 아레나에 스폰되는 적. 피격 반응(스쿼시 애니메이션, 데미지 숫자, damageable
/// 그룹 등록)은 SandbagDummy와 동일한 방식을 그대로 따른다 — 차이는 체력이 있어서
/// 다 닳으면 죽고, 가만히 서 있는 대신 플레이어를 향해 걸어간다는 점.
///
/// 예전엔 EnemySpawner가 스폰 시점에 미리 계산해준 고정 경로(BattleMapPathGrid, 정적
/// 코어가 목적지)를 한 번만 따라갔지만, 핵앤슬래시 전환으로 목적지(플레이어)가
/// 계속 움직이기 때문에 이 클래스가 직접 ArenaPathGrid를 들고 일정 주기로 스스로
/// 다시 길찾기(Repath)를 돌린다. CharacterBody3D인 이유: Projectile/TickDamageEffect의
/// 피격 판정(Area3D가 PhysicsBody3D를 감지)에 걸리려면 StaticBody가 아니라 실제로
/// 움직이는 바디여야 하고, 장애물과도 자연스럽게 충돌해야 하기 때문.
/// </summary>
public partial class Enemy : CharacterBody3D, IDamageable
{
    [Export] public NodePath IconPath = "Icon";
    [Export] public float SquashDuration = 0.06f;
    [Export] public float RecoverDuration = 0.24f;

    /// <summary>다음 웨이포인트를 향해 가고 있다고 판단할 최소 거리 — 이보다 가까워지면
    /// 다음 웨이포인트로 넘어간다. 너무 작으면 정확히 그 지점을 못 맞혀서 제자리를
    /// 맴돌 수 있어 어느 정도 여유를 둔다.</summary>
    [Export] public float WaypointReachDistance = 0.6f;

    /// <summary>목표(플레이어)를 향해 경로를 다시 계산하는 주기. 매 프레임 A*를 돌리면
    /// 적 수가 늘었을 때 비싸므로, 이 정도 주기로도 플레이어를 놓치지 않고 쫓아오는
    /// 것처럼 보이는 선에서 타협했다.</summary>
    [Export] public double RepathIntervalSeconds = 1.0;

    /// <summary>지형에 고저차가 생긴 뒤로는 적도 플레이어(FpsController)처럼 중력을 받아야
    /// 언덕 경사를 타고 오르내린다 — 안 그러면 스폰 높이에 그대로 떠 있거나 내리막에서
    /// 지형을 뚫고 미끄러진다.</summary>
    [Export] public float Gravity = 20.0f;

    private Vector3 _baseScale;
    private Tween? _hitTween;
    private EnemyDefinition _definition = new("enemy", "Enemy", 30.0, 2.0);
    private double _health;
    private readonly List<Vector3> _waypoints = new();
    private int _waypointIndex;
    private bool _dead;

    private ArenaPathGrid? _pathGrid;
    private Node3D? _target;
    private double _repathTimer;

    public void Configure(EnemyDefinition definition, ArenaPathGrid pathGrid, Node3D target)
    {
        _definition = definition;
        _health = definition.MaxHealth;
        _pathGrid = pathGrid;
        _target = target;
        _waypoints.Clear();
        _waypointIndex = 0;
        _repathTimer = 0.0; // 스폰 직후 첫 _PhysicsProcess에서 바로 경로를 계산하도록.
    }

    public override void _Ready()
    {
        AddToGroup("damageable");
        SetupIcon();
        _baseScale = Scale;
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
        if (_dead || _pathGrid is null || _target is null)
            return;

        Vector3 velocity = Velocity;
        velocity.Y -= Gravity * (float)delta;

        _repathTimer -= delta;
        if (_repathTimer <= 0)
        {
            _repathTimer = RepathIntervalSeconds;
            Repath();
        }

        if (_waypointIndex >= _waypoints.Count)
        {
            velocity.X = 0f;
            velocity.Z = 0f;
            Velocity = velocity;
            MoveAndSlide();
            return;
        }

        Vector3 target = _waypoints[_waypointIndex];
        Vector3 toTarget = target - GlobalPosition;
        toTarget.Y = 0f;

        if (toTarget.Length() <= WaypointReachDistance)
        {
            _waypointIndex++;
            return;
        }

        Vector3 direction = toTarget.Normalized();
        velocity.X = direction.X * (float)_definition.MoveSpeed;
        velocity.Z = direction.Z * (float)_definition.MoveSpeed;
        Velocity = velocity;
        MoveAndSlide();
    }

    private void Repath()
    {
        var waypoints = _pathGrid!.FindWorldPath(GlobalPosition, _target!.GlobalPosition);
        _waypoints.Clear();
        _waypointIndex = 0;
        if (waypoints is not null)
            _waypoints.AddRange(waypoints);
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
