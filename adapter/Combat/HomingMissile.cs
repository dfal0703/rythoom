using Godot;
using Rythoom.Core.Combat;
using Rythoom.Core.Items;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 아이템 "유도 미사일"이 쏘는 미사일 하나. 플레이어 앞 허공에 나타나(팝인) 정해진 몬스터(Target)를 겨누며 잠깐 떠 있다가
/// (launchDelay) 점화해 날아간다. 날아갈 때는 쫓는 몬스터 쪽으로 방향을 꺾으며(TurnRate) 가속하고, 몬스터에 닿거나
/// (HitDistance) 지형에 부딪히면 SplashRadius 안의 모든 몬스터에 피해를 주며 터진다. 쫓던 몬스터가 먼저 죽으면 가장
/// 가까운 다른 몬스터로 목표를 바꾸고, 목표가 없거나 MaxFlightSeconds를 넘기면 조용히 사라진다. 시간은 _PhysicsProcess의
/// delta 누적이라 일시정지 중에는 같이 멈춘다.
///
/// 외형은 코드로 만든다 — 금속 몸통에 붉은 노즈콘·띠·꼬리날개 네 장·노즐을 갖춘 미사일 모델(정적으로 한 번 만들어 공유,
/// 표면 셋), 점화하면 켜지는 이중 불꽃과 점화 섬광, 날아가는 동안 뒤에 남는 연기 꼬리(CPUParticles3D, 월드 좌표라 지나간
/// 자리에 남는다). 터지거나 사라진 뒤에도 꼬리가 흩어질 때까지 TrailLingerSeconds 동안 노드를 남겨 둔다.
/// 피해는 DamageSources.Missile로 들어가 무기 공격처럼 치명타와 아이템 "공격 시" 효과를 받는다.
/// </summary>
public partial class HomingMissile : Node3D
{
    [Export] public float TurnRate = 5f;
    [Export] public float StartSpeed = 7f;
    [Export] public float AccelerationSeconds = 0.5f;
    [Export] public float HitDistance = 1.0f;
    [Export] public float MaxFlightSeconds = 6f;
    [Export] public float RetargetIntervalSeconds = 0.2f;
    /// <summary>점화 전 허공에서 목표를 겨누며 몸을 돌리는 속도.</summary>
    [Export] public float AimTurnRate = 7f;
    /// <summary>나타날 때 작게 시작해 제 크기로 커지는 시간.</summary>
    [Export] public float PopInSeconds = 0.18f;
    /// <summary>점화 섬광이 가라앉는 시간.</summary>
    [Export] public float IgniteFlashSeconds = 0.18f;
    /// <summary>터진 뒤 연기 꼬리가 흩어지도록 노드를 남겨 두는 시간 — 꼬리 입자 수명(TrailLifetimeSeconds)보다 길게.</summary>
    [Export] public float TrailLingerSeconds = 0.9f;

    private const float TrailLifetimeSeconds = 0.75f;

    // 모델은 +Y가 앞(노즈콘)이 되게 _rig 안에서 만들고, _rig를 눕혀 노드의 -Z(진행 방향)로 맞춘다.
    private const float BodyHalfLength = 0.275f;
    private const float BodyRadius = 0.085f;
    private const float NozzleY = -0.43f;

    private static readonly Color PaintColor = new(0.92f, 0.3f, 0.12f);
    private static readonly StandardMaterial3D MetalMaterial = new() { AlbedoColor = new Color(0.82f, 0.84f, 0.9f), Metallic = 0.55f, Roughness = 0.35f };
    private static readonly StandardMaterial3D PaintMaterial = new() { AlbedoColor = PaintColor, Metallic = 0.2f, Roughness = 0.5f };
    private static readonly StandardMaterial3D DarkMaterial = new() { AlbedoColor = new Color(0.17f, 0.17f, 0.2f), Metallic = 0.5f, Roughness = 0.5f };
    private static readonly StandardMaterial3D OuterFlameMaterial = CreateGlowMaterial(new Color(1f, 0.5f, 0.1f, 0.85f));
    private static readonly StandardMaterial3D InnerFlameMaterial = CreateGlowMaterial(new Color(1f, 0.95f, 0.7f, 0.95f));
    private static readonly StandardMaterial3D GlowMaterial = CreateGlowMaterial(new Color(1f, 0.7f, 0.3f, 0.6f));
    private static readonly Mesh OuterFlameMesh = new CylinderMesh { TopRadius = 0.065f, BottomRadius = 0f, Height = 0.55f, RadialSegments = 8 };
    private static readonly Mesh InnerFlameMesh = new CylinderMesh { TopRadius = 0.035f, BottomRadius = 0f, Height = 0.36f, RadialSegments = 8 };
    private static readonly Mesh GlowMesh = new SphereMesh { Radius = 0.12f, Height = 0.24f, RadialSegments = 12, Rings = 6 };
    private static Mesh? _modelMesh;
    private static StandardMaterial3D? _smokeMaterial;
    private static Gradient? _smokeColors;
    private static Curve? _smokeGrowth;

    private Node3D? _target;
    private double _damage;
    private float _splashRadius;
    private float _maxSpeed;
    private float _launchDelay;
    private Vector3 _direction = Vector3.Forward;

    private Node3D _rig = null!;
    private Node3D _flame = null!;
    private MeshInstance3D _glow = null!;
    private CpuParticles3D _trail = null!;

    private float _armedFor;
    private bool _launched;
    private float _flightAge;
    private float _retargetTimer;
    private float _flamePhase;
    private bool _retired;
    private float _lingerRemaining;

    /// <summary>미사일을 만들고 트리에 넣기 전에 부른다. facing은 나타났을 때 처음 향하는 방향, launchDelay는 나타난 뒤
    /// 점화까지 기다리는 시간이다.</summary>
    public void Configure(Node3D? target, double damage, float splashRadius, float speed, Vector3 facing, float launchDelay)
    {
        _target = target;
        _damage = damage;
        _splashRadius = splashRadius;
        _maxSpeed = speed;
        _direction = facing.Normalized();
        _launchDelay = launchDelay;
    }

    public override void _Ready()
    {
        _flamePhase = GD.Randf() * Mathf.Tau;

        // +Y(노즈콘)를 -Z(진행 방향)로 눕힌다.
        _rig = new Node3D { RotationDegrees = new Vector3(-90f, 0f, 0f), Scale = Vector3.One * 0.2f };
        AddChild(_rig);

        _modelMesh ??= BuildModelMesh();
        _rig.AddChild(new MeshInstance3D { Mesh = _modelMesh, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        _flame = new Node3D { Visible = false };
        _rig.AddChild(_flame);
        AddFlamePart(OuterFlameMesh, OuterFlameMaterial, NozzleY - 0.275f);
        AddFlamePart(InnerFlameMesh, InnerFlameMaterial, NozzleY - 0.18f);

        _glow = new MeshInstance3D
        {
            Mesh = GlowMesh,
            MaterialOverride = GlowMaterial,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(0f, NozzleY - 0.05f, 0f),
            Visible = false,
        };
        _rig.AddChild(_glow);

        _trail = CreateTrail();
        AddChild(_trail);

        FaceDirection();
    }

    private void AddFlamePart(Mesh mesh, Material material, float centerY)
    {
        _flame.AddChild(new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Position = new Vector3(0f, centerY, 0f),
        });
    }

    private static StandardMaterial3D CreateGlowMaterial(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        AlbedoColor = color,
    };

    /// <summary>금속 몸통(표면 0) / 붉은 도장 — 노즈콘·띠·꼬리날개(표면 1) / 어두운 꼬리부·노즐(표면 2)을 한 메쉬로 합친다.</summary>
    private static Mesh BuildModelMesh()
    {
        var metal = new SurfaceTool();
        var paint = new SurfaceTool();
        var dark = new SurfaceTool();
        foreach (var tool in new[] { metal, paint, dark })
            tool.Begin(Mesh.PrimitiveType.Triangles);

        metal.AppendFrom(new CylinderMesh { TopRadius = BodyRadius, BottomRadius = BodyRadius, Height = BodyHalfLength * 2f, RadialSegments = 16 },
            0, Transform3D.Identity);
        paint.AppendFrom(new CylinderMesh { TopRadius = 0f, BottomRadius = BodyRadius, Height = 0.22f, RadialSegments = 16 },
            0, new Transform3D(Basis.Identity, new Vector3(0f, BodyHalfLength + 0.11f, 0f)));
        paint.AppendFrom(new CylinderMesh { TopRadius = BodyRadius + 0.004f, BottomRadius = BodyRadius + 0.004f, Height = 0.05f, RadialSegments = 16 },
            0, new Transform3D(Basis.Identity, new Vector3(0f, 0.1f, 0f)));
        dark.AppendFrom(new CylinderMesh { TopRadius = BodyRadius * 0.85f, BottomRadius = BodyRadius * 0.7f, Height = 0.13f, RadialSegments = 16 },
            0, new Transform3D(Basis.Identity, new Vector3(0f, -BodyHalfLength - 0.065f, 0f)));
        dark.AppendFrom(new CylinderMesh { TopRadius = 0.05f, BottomRadius = 0.075f, Height = 0.08f, RadialSegments = 12 },
            0, new Transform3D(Basis.Identity, new Vector3(0f, NozzleY + 0.04f, 0f)));

        var fin = new BoxMesh { Size = new Vector3(0.13f, 0.2f, 0.014f) };
        for (int i = 0; i < 4; i++)
        {
            var spin = new Basis(Vector3.Up, Mathf.Pi * 0.5f * i);
            var offset = spin * new Vector3(BodyRadius + 0.05f, -0.2f, 0f);
            paint.AppendFrom(fin, 0, new Transform3D(spin, offset));
        }

        var mesh = new ArrayMesh();
        metal.Commit(mesh);
        paint.Commit(mesh);
        dark.Commit(mesh);
        mesh.SurfaceSetMaterial(0, MetalMaterial);
        mesh.SurfaceSetMaterial(1, PaintMaterial);
        mesh.SurfaceSetMaterial(2, DarkMaterial);
        return mesh;
    }

    /// <summary>뒤에 남는 연기 꼬리 — 점화하기 전에는 꺼 둔다. 입자는 월드 좌표에 남아 미사일이 지나간 자리에 흩어진다.</summary>
    private static CpuParticles3D CreateTrail()
    {
        _smokeMaterial ??= new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            CullMode = BaseMaterial3D.CullModeEnum.Disabled,
            VertexColorUseAsAlbedo = true,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
            AlbedoTexture = CreatePuffTexture(),
        };

        if (_smokeColors is null)
        {
            _smokeColors = new Gradient();
            _smokeColors.SetOffset(0, 0f);
            _smokeColors.SetColor(0, new Color(1f, 0.8f, 0.45f, 0.9f));
            _smokeColors.SetOffset(1, 1f);
            _smokeColors.SetColor(1, new Color(0.45f, 0.45f, 0.48f, 0f));
            _smokeColors.AddPoint(0.22f, new Color(0.7f, 0.68f, 0.66f, 0.6f));
        }

        if (_smokeGrowth is null)
        {
            _smokeGrowth = new Curve();
            _smokeGrowth.AddPoint(new Vector2(0f, 0.45f));
            _smokeGrowth.AddPoint(new Vector2(1f, 1.5f));
        }

        return new CpuParticles3D
        {
            Emitting = false,
            Amount = 56,
            Lifetime = TrailLifetimeSeconds,
            LocalCoords = false,
            Position = new Vector3(0f, 0f, 0.55f),
            Direction = new Vector3(0f, 0f, 1f),
            Spread = 22f,
            InitialVelocityMin = 0.15f,
            InitialVelocityMax = 0.6f,
            Gravity = new Vector3(0f, 0.5f, 0f),
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere,
            EmissionSphereRadius = 0.04f,
            ScaleAmountMin = 0.85f,
            ScaleAmountMax = 1.15f,
            ScaleAmountCurve = _smokeGrowth,
            ColorRamp = _smokeColors,
            Mesh = new QuadMesh { Size = new Vector2(0.4f, 0.4f), Material = _smokeMaterial },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
    }

    /// <summary>가운데가 짙고 가장자리로 투명해지는 둥근 연기 한 점.</summary>
    private static Texture2D CreatePuffTexture()
    {
        var gradient = new Gradient();
        gradient.SetColor(0, new Color(1f, 1f, 1f, 1f));
        gradient.SetColor(1, new Color(1f, 1f, 1f, 0f));
        return new GradientTexture2D
        {
            Gradient = gradient,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
            Width = 64,
            Height = 64,
        };
    }

    public override void _PhysicsProcess(double delta)
    {
        float step = (float)delta;
        if (_retired)
        {
            _lingerRemaining -= step;
            if (_lingerRemaining <= 0f)
                QueueFree();
        }
        else if (!_launched)
            TickArming(step);
        else
            TickFlight(step);
    }

    /// <summary>점화 전 — 작게 나타나 제 크기로 커지고, 목표를 겨누며 살짝 떠 있다가 launchDelay가 되면 점화한다.</summary>
    private void TickArming(float step)
    {
        _armedFor += step;

        float pop = Mathf.Clamp(_armedFor / PopInSeconds, 0f, 1f);
        float eased = 1f - (1f - pop) * (1f - pop);
        _rig.Scale = Vector3.One * Mathf.Lerp(0.2f, 1f, eased);
        _rig.Position = new Vector3(0f, 0f, Mathf.Sin(_armedFor * 8f) * 0.02f);

        RetargetIfNeeded(step);
        if (IsTargetValid())
        {
            Vector3 aim = (_target!.GlobalPosition + Vector3.Up * 0.3f - GlobalPosition).Normalized();
            _direction = _direction.Slerp(aim, Mathf.Min(1f, AimTurnRate * step)).Normalized();
        }
        FaceDirection();

        if (_armedFor >= _launchDelay)
            Ignite();
    }

    private void Ignite()
    {
        _launched = true;
        _flightAge = 0f;
        _rig.Scale = Vector3.One;
        _rig.Position = Vector3.Zero;
        _flame.Visible = true;
        _glow.Visible = true;
        _trail.Emitting = true;
    }

    private void TickFlight(float step)
    {
        _flightAge += step;
        AnimateFlame();
        if (_flightAge >= MaxFlightSeconds)
        {
            Retire();
            return;
        }

        RetargetIfNeeded(step);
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

        float speed = Mathf.Lerp(StartSpeed, _maxSpeed, Mathf.Clamp(_flightAge / AccelerationSeconds, 0f, 1f));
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

    /// <summary>불꽃이 일렁이고, 점화 직후에는 섬광이 크게 번졌다 가라앉는다.</summary>
    private void AnimateFlame()
    {
        float wobble = _flightAge * 46f + _flamePhase;
        _flame.Scale = new Vector3(1f + 0.12f * Mathf.Sin(wobble * 1.3f), 0.85f + 0.25f * Mathf.Sin(wobble), 1f + 0.12f * Mathf.Cos(wobble * 1.7f));

        float flash = Mathf.Max(0f, 1f - _flightAge / IgniteFlashSeconds);
        _glow.Scale = Vector3.One * (1f + 2.4f * flash);
    }

    /// <summary>목표가 없거나 죽었으면 RetargetIntervalSeconds마다 가장 가까운 몬스터로 목표를 바꾼다.</summary>
    private void RetargetIfNeeded(float step)
    {
        _retargetTimer -= step;
        if (IsTargetValid() || _retargetTimer > 0f)
            return;

        _retargetTimer = RetargetIntervalSeconds;
        _target = FindNearestMonster(GlobalPosition, float.MaxValue);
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
        foreach (Node node in GetTree().GetNodesInGroup(Groups.Monster))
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
        foreach (Node node in GetTree().GetNodesInGroup(Groups.Monster))
        {
            if (node is Node3D target && node is IDamageable damageable
                && target.GlobalPosition.DistanceTo(center) <= _splashRadius)
                damageable.TakeDamage(_damage, DamageSources.Missile);
        }

        ExplosionEffectSpawner.Spawn(this, center, _splashRadius);
        GlobalPosition = center;
        Retire();
    }

    /// <summary>모델과 불꽃을 치우고 연기 꼬리가 흩어질 때까지만 노드를 남긴다.</summary>
    private void Retire()
    {
        _retired = true;
        _lingerRemaining = TrailLingerSeconds;
        _rig.Visible = false;
        _trail.Emitting = false;
    }

    /// <summary>플레이어 앞 허공에 단계 수만큼 미사일을 늘어놓는다 — 서로 다른 가까운 몬스터를 하나씩 맡고, 몬스터가
    /// 모자라면 가장 가까운 것을 같이 쫓는다. 미사일은 시선 방향(수평)으로 DistanceInFront만큼 앞에서 좌우로 벌려 놓이고,
    /// 벽·지형에 파묻히면 그 앞으로 끌어당긴다. 한 발씩 조금 간격을 두고 점화한다. 사거리(ItemEffects.MissileRange) 안에
    /// 몬스터가 없으면 아무것도 쏘지 않고 false를 반환한다.</summary>
    public static bool LaunchVolley(Node3D launcher, int count, double damage)
    {
        Camera3D? camera = launcher.GetViewport().GetCamera3D();
        Vector3 eye = camera?.GlobalPosition ?? launcher.GlobalPosition + Vector3.Up * 1.4f;

        var candidates = new System.Collections.Generic.List<(float distance, Node3D monster)>();
        foreach (Node node in launcher.GetTree().GetNodesInGroup(Groups.Monster))
        {
            if (node is not Enemy { IsDead: false } monster || monster.IsQueuedForDeletion())
                continue;
            float distance = monster.GlobalPosition.DistanceTo(eye);
            if (distance <= ItemEffects.MissileRange)
                candidates.Add((distance, monster));
        }
        if (candidates.Count == 0)
            return false;
        candidates.Sort((a, b) => a.distance.CompareTo(b.distance));

        Vector3 forward = -(camera?.GlobalBasis.Z ?? launcher.GlobalBasis.Z);
        forward.Y = 0f;
        forward = forward.LengthSquared() < 0.0001f ? Vector3.Forward : forward.Normalized();
        Vector3 right = forward.Cross(Vector3.Up).Normalized();

        var space = launcher.GetWorld3D().DirectSpaceState;
        var scene = launcher.GetTree().CurrentScene;
        for (int i = 0; i < count; i++)
        {
            float lateral = (i - (count - 1) * 0.5f) * (float)ItemEffects.MissileSpawnSpread;
            float lift = (i % 2 == 0 ? -0.2f : 0.05f);
            Vector3 spawn = eye + forward * (float)ItemEffects.MissileSpawnDistance + right * lateral + Vector3.Up * lift;
            spawn = PullInFrontOfWalls(space, eye, spawn);

            var target = candidates[Mathf.Min(i, candidates.Count - 1)].monster;
            var missile = new HomingMissile();
            missile.Configure(target, damage, (float)ItemEffects.MissileSplashRadius, (float)ItemEffects.MissileSpeed,
                forward + Vector3.Up * 0.35f, (float)ItemEffects.MissileLaunchDelaySeconds + i * 0.12f);
            missile.Position = spawn;
            scene.AddChild(missile);
        }
        return true;
    }

    /// <summary>eye에서 spawn까지 벽·지형이 가로막으면 부딪힌 자리 바로 앞으로 당긴다.</summary>
    private static Vector3 PullInFrontOfWalls(PhysicsDirectSpaceState3D space, Vector3 eye, Vector3 spawn)
    {
        var query = PhysicsRayQueryParameters3D.Create(eye, spawn);
        query.CollisionMask = 3; // 장애물 + 지형
        var hit = space.IntersectRay(query);
        if (hit.Count == 0)
            return spawn;

        Vector3 direction = (spawn - eye).Normalized();
        return hit["position"].AsVector3() - direction * 0.4f;
    }
}
