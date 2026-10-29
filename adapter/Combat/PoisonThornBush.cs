using Godot;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 숲 맵의 독가시 덤불. 플레이어가 반경(Radius) 안에 닿아 있는 동안 중독을 건다(PlayerHealth.ApplyPoison —
/// 수치는 PoisonBush) — 덤불을 벗어나도 지속시간이 남아 있는 동안은 독이 계속 들어온다. 몬스터는 영향을 받지
/// 않는다. 중독 상태는 화면 가장자리의 초록빛(ScreenFlash)으로 보여 주므로 따로 알림을 띄우지 않는다.
///
/// 외형은 코드로 만든다 — 어두운 초록 덤불 덩어리와 보랏빛 가시, 범위를 보여주는 바닥 고리(다가가기 전에 피할 수
/// 있게). 덤불이 맵에 수십 개라 메쉬·재질은 전부 정적으로 공유한다: 덩어리와 가시를 합친 몸통 메쉬 몇 종류(BodyVariantCount)를
/// 돌려 쓰고 덤불마다 회전·크기만 달리해, 덤불 하나가 그리는 호출이 몸통 2 + 고리 1 + 바닥 1로 고정된다.
/// 시간은 _PhysicsProcess를 쓰므로 일시정지 중에는 멈춘다.
/// </summary>
public partial class PoisonThornBush : Node3D
{
    [Export] public float Radius = 2f;
    /// <summary>이 높이 차(m) 이상 위/아래에 있으면 범위 안으로 치지 않는다 — 절벽 위/아래에서 평면 거리만 맞아
    /// 중독되는 걸 막는다.</summary>
    [Export] public float MaxVerticalReach = 2.5f;

    private const int BodyVariantCount = 4;
    private const int MoundsPerBody = 7;
    private const int ThornsPerBody = 18;

    private static readonly Color RingColor = new(0.6f, 0.25f, 0.75f, 0.55f);

    private static readonly StandardMaterial3D LeafMaterial = new() { AlbedoColor = new Color(0.13f, 0.3f, 0.14f), Roughness = 0.9f };
    private static readonly StandardMaterial3D ThornMaterial = new() { AlbedoColor = new Color(0.55f, 0.2f, 0.65f), Roughness = 0.9f };
    private static readonly StandardMaterial3D RingMaterial = CreateFlatMaterial(RingColor);
    private static readonly StandardMaterial3D FloorMaterial = CreateFlatMaterial(RingColor with { A = 0.16f });

    /// <summary>반지름 1 기준 — 덤불마다 Radius를 곱해 늘린다.</summary>
    private static readonly Mesh UnitRingMesh = new TorusMesh { InnerRadius = 0.95f, OuterRadius = 1f };
    private static readonly Mesh UnitFloorMesh = new CylinderMesh { TopRadius = 1f, BottomRadius = 1f, Height = 0.02f, RadialSegments = 32 };
    private static Mesh[]? _bodyVariants;

    private Node3D? _player;
    private PlayerHealth? _playerHealth;

    public override void _Ready()
    {
        AddToGroup(Groups.PoisonBush);
        BuildVisuals();
    }

    private static StandardMaterial3D CreateFlatMaterial(Color color) => new()
    {
        AlbedoColor = color,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
    };

    private void BuildVisuals()
    {
        ulong id = GetInstanceId();

        var ring = CreateMesh(UnitRingMesh, RingMaterial);
        ring.Position = new Vector3(0f, 0.06f, 0f);
        ring.Scale = new Vector3(Radius, 0.5f, Radius);

        var floor = CreateMesh(UnitFloorMesh, FloorMaterial);
        floor.Position = new Vector3(0f, 0.04f, 0f);
        floor.Scale = new Vector3(Radius, 1f, Radius);

        _bodyVariants ??= BuildBodyVariants();
        var body = CreateMesh(_bodyVariants[(int)(id % BodyVariantCount)], null);
        body.RotationDegrees = new Vector3(0f, id * 137 % 360, 0f);
        body.Scale = Vector3.One * (0.9f + id * 31 % 26 / 100f);
    }

    private MeshInstance3D CreateMesh(Mesh mesh, Material? material)
    {
        var instance = new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(instance);
        return instance;
    }

    /// <summary>덩어리(표면 0)와 가시(표면 1)를 한 메쉬로 합친 몸통을 BodyVariantCount가지 만든다.</summary>
    private static Mesh[] BuildBodyVariants()
    {
        var variants = new Mesh[BodyVariantCount];
        for (int v = 0; v < BodyVariantCount; v++)
        {
            var random = new RandomNumberGenerator { Seed = (ulong)(v + 1) * 7919UL };
            var leaves = new SurfaceTool();
            leaves.Begin(Mesh.PrimitiveType.Triangles);
            var thorns = new SurfaceTool();
            thorns.Begin(Mesh.PrimitiveType.Triangles);

            for (int i = 0; i < MoundsPerBody; i++)
            {
                float angle = random.RandfRange(0f, Mathf.Tau);
                float distance = i == 0 ? 0f : random.RandfRange(0.45f, 1.1f);
                float size = random.RandfRange(0.45f, 0.75f);
                var mound = new SphereMesh { Radius = size, Height = size * 1.4f, RadialSegments = 10, Rings = 5 };
                var position = new Vector3(Mathf.Cos(angle) * distance, size * 0.55f, Mathf.Sin(angle) * distance);
                leaves.AppendFrom(mound, 0, new Transform3D(Basis.Identity, position));
            }

            for (int i = 0; i < ThornsPerBody; i++)
            {
                float angle = random.RandfRange(0f, Mathf.Tau);
                float distance = random.RandfRange(0.2f, 1.1f);
                float height = random.RandfRange(0.3f, 0.6f);
                var thorn = new CylinderMesh { TopRadius = 0f, BottomRadius = 0.06f, Height = height, RadialSegments = 5 };
                var position = new Vector3(Mathf.Cos(angle) * distance, 0.5f + height * 0.3f, Mathf.Sin(angle) * distance);
                // 바깥으로 기울어 삐죽 솟은 가시.
                var tilt = Basis.FromEuler(new Vector3(Mathf.DegToRad(Mathf.Sin(angle) * 35f), 0f, Mathf.DegToRad(-Mathf.Cos(angle) * 35f)));
                thorns.AppendFrom(thorn, 0, new Transform3D(tilt, position));
            }

            var mesh = new ArrayMesh();
            leaves.Commit(mesh);
            thorns.Commit(mesh);
            mesh.SurfaceSetMaterial(0, LeafMaterial);
            mesh.SurfaceSetMaterial(1, ThornMaterial);
            variants[v] = mesh;
        }
        return variants;
    }

    public override void _PhysicsProcess(double delta)
    {
        _player ??= GetTree().GetFirstNodeInGroup(Groups.Player) as Node3D;
        if (_player is null || !IsInsideRange(_player.GlobalPosition))
            return;

        _playerHealth ??= _player.GetNodeOrNull<PlayerHealth>("Health");
        if (_playerHealth is null || _playerHealth.IsDead)
            return;

        _playerHealth.ApplyPoison(PoisonBush.DamagePerSecond, PoisonBush.DurationSeconds);
    }

    private bool IsInsideRange(Vector3 position)
    {
        Vector3 offset = position - GlobalPosition;
        if (Mathf.Abs(offset.Y) > MaxVerticalReach)
            return false;
        return new Vector2(offset.X, offset.Z).Length() <= Radius;
    }
}
