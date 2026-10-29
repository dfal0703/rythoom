using Godot;
using Rythoom.Core.Combat;
using Rythoom.Core.Items;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 아이템 "유도 미사일"이 쏘는 미사일 하나. 위로 솟았다가 정해진 몬스터(Target)를 쫓아 방향을 꺾으며
/// (TurnRate) 가속하고, 몬스터에 닿거나(HitDistance) 지형에 부딪히면 SplashRadius 안의 모든 몬스터에 피해를
/// 주며 터진다. 쫓던 몬스터가 먼저 죽으면 가장 가까운 다른 몬스터로 목표를 바꾸고, 목표가 없거나 MaxFlightSeconds를
/// 넘기면 조용히 사라진다. 시간은 _PhysicsProcess의 delta 누적이라 일시정지 중에는 같이 멈춘다.
///
/// 외형은 코드로 만든다 — 주황색 캡슐 몸통과 뒤쪽의 밝은 불꽃 구체(진행 방향을 향한다).
/// 피해는 DamageSources.Missile로 들어가 무기 공격처럼 치명타와 아이템 "공격 시" 효과를 받는다.
/// </summary>
public partial class HomingMissile : Node3D
{
    private const string MonsterGroup = "monster";

    [Export] public float TurnRate = 5f;
    [Export] public float StartSpeed = 8f;
    [Export] public float AccelerationSeconds = 0.5f;
    [Export] public float HitDistance = 1.0f;
    [Export] public float MaxFlightSeconds = 6f;
    [Export] public float RetargetIntervalSeconds = 0.2f;
    [Export] public Color BodyColor = new(1f, 0.55f, 0.15f, 1f);
    [Export] public Color FlameColor = new(1f, 0.95f, 0.6f, 1f);

    private Node3D? _target;
    private double _damage;
    private float _splashRadius;
    private float _maxSpeed;
    private Vector3 _direction = Vector3.Up;
    private float _age;
    private float _retargetTimer;
    private bool _exploded;

    /// <summary>미사일을 만들고 트리에 넣기 전에 부른다. initialDirection은 처음 날아가는 방향(보통 위쪽으로 솟는다).</summary>
    public void Configure(Node3D? target, double damage, float splashRadius, float speed, Vector3 initialDirection)
    {
        _target = target;
        _damage = damage;
        _splashRadius = splashRadius;
        _maxSpeed = speed;
        _direction = initialDirection.Normalized();
    }

    public override void _Ready()
    {
        var body = new MeshInstance3D
        {
            Mesh = new CapsuleMesh { Radius = 0.12f, Height = 0.7f },
            MaterialOverride = CreateMaterial(BodyColor),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // 캡슐은 Y축이 길이 방향이라 -Z(진행 방향)로 눕힌다.
            RotationDegrees = new Vector3(90f, 0f, 0f),
        };
        AddChild(body);

        var flame = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.14f, Height = 0.28f },
            MaterialOverride = CreateMaterial(FlameColor),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(0f, 0f, 0.4f),
        };
        AddChild(flame);

        FaceDirection();
    }

    private static StandardMaterial3D CreateMaterial(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        AlbedoColor = color,
    };

    public override void _PhysicsProcess(double delta)
    {
        if (_exploded)
            return;

        float step = (float)delta;
        _age += step;
        if (_age >= MaxFlightSeconds)
        {
            QueueFree();
            return;
        }

        _retargetTimer -= step;
        if (!IsTargetValid() && _retargetTimer <= 0f)
        {
            _retargetTimer = RetargetIntervalSeconds;
            _target = FindNearestMonster(GlobalPosition, float.MaxValue);
        }

        if (IsTargetValid())
        {
            Vector3 aim = _target!.GlobalPosition + Vector3.Up * 0.3f - GlobalPosition;
            if (aim.Length() <= HitDistance)
            {
                Explode(GlobalPosition);
                return;
            }
            _direction = _direction.Slerp(aim.Normalized(), Mathf.Min(1f, TurnRate * step)).Normalized();
        }

        float speed = Mathf.Lerp(StartSpeed, _maxSpeed, Mathf.Clamp(_age / AccelerationSeconds, 0f, 1f));
        Vector3 from = GlobalPosition;
        Vector3 to = from + _direction * speed * step;

        var query = PhysicsRayQueryParameters3D.Create(from, to);
        query.CollisionMask = 3; // 장애물 + 지형
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        if (hit.Count > 0)
        {
            Explode(hit["position"].AsVector3());
            return;
        }

        GlobalPosition = to;
        FaceDirection();
    }

    private bool IsTargetValid() =>
        _target is Enemy { IsDead: false } enemy && IsInstanceValid(enemy) && !enemy.IsQueuedForDeletion();

    /// <summary>진행 방향이 -Z가 되게 몸을 돌린다.</summary>
    private void FaceDirection()
    {
        if (_direction.LengthSquared() < 0.0001f)
            return;
        Vector3 up = Mathf.Abs(_direction.Dot(Vector3.Up)) > 0.99f ? Vector3.Right : Vector3.Up;
        LookAt(GlobalPosition + _direction, up);
    }

    private Node3D? FindNearestMonster(Vector3 from, float maxDistance)
    {
        Node3D? best = null;
        float bestDistance = maxDistance;
        foreach (Node node in GetTree().GetNodesInGroup(MonsterGroup))
        {
            if (node is not Enemy { IsDead: false } monster || monster.IsQueuedForDeletion())
                continue;
            float distance = monster.GlobalPosition.DistanceTo(from);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = monster;
            }
        }
        return best;
    }

    private void Explode(Vector3 center)
    {
        _exploded = true;

        foreach (Node node in GetTree().GetNodesInGroup(MonsterGroup))
        {
            if (node is Node3D target && node is IDamageable damageable
                && target.GlobalPosition.DistanceTo(center) <= _splashRadius)
                damageable.TakeDamage(_damage, DamageSources.Missile);
        }

        ExplosionEffectSpawner.Spawn(this, center, _splashRadius);
        QueueFree();
    }

    /// <summary>player 위치 근처에서 단계 수만큼 미사일을 쏜다 — 서로 다른 가까운 몬스터를 하나씩 맡고, 몬스터가
    /// 모자라면 가장 가까운 것을 같이 쫓는다. 사거리(ItemEffects.MissileRange) 안에 몬스터가 없으면 아무것도 쏘지
    /// 않고 false를 반환한다.</summary>
    public static bool LaunchVolley(Node3D launcher, int count, double damage)
    {
        Vector3 origin = launcher.GlobalPosition + Vector3.Up * 1.4f;
        var candidates = new System.Collections.Generic.List<(float distance, Node3D monster)>();
        foreach (Node node in launcher.GetTree().GetNodesInGroup(MonsterGroup))
        {
            if (node is not Enemy { IsDead: false } monster || monster.IsQueuedForDeletion())
                continue;
            float distance = monster.GlobalPosition.DistanceTo(origin);
            if (distance <= ItemEffects.MissileRange)
                candidates.Add((distance, monster));
        }
        if (candidates.Count == 0)
            return false;

        candidates.Sort((a, b) => a.distance.CompareTo(b.distance));
        var scene = launcher.GetTree().CurrentScene;
        for (int i = 0; i < count; i++)
        {
            var target = candidates[Mathf.Min(i, candidates.Count - 1)].monster;
            // 위쪽으로 솟되 발사마다 옆으로 벌어져 겹치지 않게 한다.
            float yaw = Mathf.Tau * i / Mathf.Max(count, 1) + (float)GD.RandRange(0.0, 0.8);
            var direction = new Vector3(Mathf.Cos(yaw) * 0.5f, 1f, Mathf.Sin(yaw) * 0.5f);

            var missile = new HomingMissile();
            missile.Configure(target, damage, (float)ItemEffects.MissileSplashRadius, (float)ItemEffects.MissileSpeed, direction);
            missile.Position = origin;
            scene.AddChild(missile);
        }
        return true;
    }
}
