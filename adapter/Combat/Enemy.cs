using System.Collections.Generic;
using Godot;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 배틀맵에 스폰되는 적. 피격 반응(스쿼시 애니메이션, 데미지 숫자, damageable
/// 그룹 등록)은 SandbagDummy와 동일한 방식을 그대로 따른다 — 차이는 체력이 있어서
/// 다 닳으면 죽고, 가만히 서 있는 대신 EnemySpawner가 미리 계산해준 경로
/// (BattleMapPathGrid.FindWorldPath)를 따라 코어 쪽으로 걸어간다는 점.
/// CharacterBody3D인 이유: Projectile/TickDamageEffect의 피격 판정(Area3D가
/// PhysicsBody3D를 감지)에 걸리려면 StaticBody가 아니라 실제로 움직이는 바디여야
/// 하고, 벽(Walls)과도 자연스럽게 충돌해야 하기 때문.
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

    private Vector3 _baseScale;
    private Tween? _hitTween;
    private EnemyDefinition _definition = new("enemy", "Enemy", 30.0, 2.0);
    private double _health;
    private readonly List<Vector3> _waypoints = new();
    private int _waypointIndex;
    private bool _dead;

    public void Configure(EnemyDefinition definition, IEnumerable<Vector3> waypoints)
    {
        _definition = definition;
        _health = definition.MaxHealth;
        _waypoints.Clear();
        _waypoints.AddRange(waypoints);
        _waypointIndex = 0;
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
        if (_dead)
            return;

        if (_waypointIndex >= _waypoints.Count)
        {
            Velocity = Vector3.Zero;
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
        Velocity = new Vector3(direction.X * (float)_definition.MoveSpeed, Velocity.Y, direction.Z * (float)_definition.MoveSpeed);
        MoveAndSlide();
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
