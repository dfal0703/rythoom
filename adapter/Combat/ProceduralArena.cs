using System.Collections.Generic;
using Godot;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 핵앤슬래시 오픈 아레나 — 절차적으로 흩뿌린 장애물 + 언덕(고저차) 지형을 씬 시작
/// 시 런타임에 생성한다. 기존 battlemap1의 손으로 배치한 디펜스용 벽/코어 구조
/// (폐기됨)를 대체: 맵마다 씬을 새로 그릴 필요 없이 시드만 바뀌면 매 판 다른 배치가
/// 나온다.
///
/// 크기는 기존 battlemap1 플레이 가능 영역(약 52x52) 대비 한 변 기준 4배(제안서
/// 반영 예정)로 잡아 기본값을 200x200(ArenaHalfSize=100)로 둠 — 정확한 배율은
/// 기획 확정 전까지 이 Export 값으로 조정 가능하게 열어둔다.
///
/// 지형은 Core.MapGen.TerrainHeightField(순수 C# fBm Perlin 노이즈)로 높이를 구하고,
/// SurfaceTool로 격자 메쉬를 구운 뒤 Mesh.CreateTrimeshShape()로 그 메쉬와 정확히
/// 일치하는 콜리전을 만든다 — 별도 하이트맵 콜리전 리소스를 손으로 맞추다 시각
/// 확인 없이 어긋나는 걸 피하기 위해서다.
/// </summary>
public partial class ProceduralArena : Node3D
{
    [Export] public float ArenaHalfSize = 100f;
    [Export] public float SafeZoneRadius = 10f;
    [Export] public float MinObstacleSpacing = 6f;
    [Export] public float ObstacleRadius = 1.2f;
    [Export] public int ObstacleCount = 160;

    /// <summary>지형 격자 한 칸의 월드 크기(m) — 작을수록 언덕이 매끈해지지만 폴리곤 수가 늘어난다.</summary>
    [Export] public float TerrainStep = 2f;
    /// <summary>가장 높은 언덕/가장 깊은 골짜기의 진폭(m).</summary>
    [Export] public float TerrainMaxHeight = 16f;
    /// <summary>노이즈 스케일 — 클수록 언덕이 완만하고 넓게, 작을수록 자잘하고 가파르게 나온다.
    /// 높이(TerrainMaxHeight)를 키우면 경사도 같이 가팔라지므로, 걸을 수 있는 언덕으로
    /// 남기려면 이 값도 같이 키워야 한다.</summary>
    [Export] public float TerrainNoiseScale = 55f;
    /// <summary>스폰 안전지대(SafeZoneRadius) 밖에서 지형이 완전한 높이로 올라오기까지의 블렌딩 거리.
    /// 고저차가 커진 만큼 스폰 근처에서 갑자기 가팔라지지 않도록 넉넉하게 잡는다.</summary>
    [Export] public float SafeZoneBlend = 10f;
    /// <summary>이 값보다 가파른 경사(수평 거리당 높이 차 비율)는 절벽으로 취급해 걸을 수 없음으로
    /// 표시. 1.0 ≈ 45도로, CharacterBody3D 기본 floor_max_angle(약 45도)과 맞춰서 "물리적으로
    /// 오를 수 있는 경사인데 길찾기만 막는" 불일치가 없게 했다.</summary>
    [Export] public double MaxWalkableSlope = 1.0;
    /// <summary>지형 높이를 이 간격으로 반올림해서 계단(테라스) 모양으로 만든다 — 둥근
    /// 곡면 대신 평평한 단과 급격한 턱으로 각진 느낌을 낸다. 0이면 테라스 없이 매끈한 원래 곡면.</summary>
    [Export] public float TerraceStep = 3f;
    /// <summary>언덕 지역/평지 지역을 나누는 마스크 노이즈의 스케일 — 개별 언덕(TerrainNoiseScale)보다
    /// 훨씬 크게 잡아야 "지도 한 켠은 아예 평지" 같은 넓은 구간이 생긴다.</summary>
    [Export] public float FlatRegionNoiseScale = 90f;
    /// <summary>0~1. 이 값보다 낮은 마스크 노이즈 구간은 완전한 평지로 눌린다 — 클수록
    /// 지도에서 평지가 차지하는 비중이 커진다.</summary>
    [Export] public double FlatRegionThreshold = 0.35;

    /// <summary>-1이면 매 판 다른 랜덤 시드를 사용. 재현 가능한 테스트가 필요하면 고정값 지정.</summary>
    [Export] public int Seed = -1;
    [Export] public NodePath EnemySpawnerPath = "EnemySpawner";

    private static readonly StandardMaterial3D GrassMaterial = new()
    {
        AlbedoColor = new Color(0.29f, 0.5f, 0.22f),
        Roughness = 1.0f,
        // 지형 메쉬 삼각형 감김 순서를 시각적으로 확인할 방법이 없는 환경에서 만들어서,
        // 혹시 뒤집혀도 안 보이는 면이 생기지 않도록 양면 렌더링으로 안전장치를 둔다.
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private static readonly StandardMaterial3D ObstacleMaterial = new()
    {
        AlbedoColor = new Color(0.42f, 0.4f, 0.38f),
        Roughness = 0.9f,
    };

    public ArenaPathGrid PathGrid { get; private set; } = null!;
    public TerrainHeightField HeightField { get; private set; } = null!;

    public override void _Ready()
    {
        int seed = Seed >= 0 ? Seed : (int)GD.Randi();
        HeightField = new TerrainHeightField(seed, TerrainNoiseScale, TerrainMaxHeight, SafeZoneRadius, SafeZoneBlend,
            TerraceStep, FlatRegionNoiseScale, FlatRegionThreshold);

        var generator = new ProceduralMapGenerator(ArenaHalfSize, SafeZoneRadius, MinObstacleSpacing, ObstacleRadius);
        var obstacles = generator.Generate(seed, ObstacleCount);

        BuildTerrain();
        BuildBoundaryWalls();
        BuildObstacles(obstacles);

        PathGrid = ArenaPathGrid.Build(ArenaHalfSize, obstacles, HeightField, MaxWalkableSlope);

        if (HasNode(EnemySpawnerPath) && GetNode(EnemySpawnerPath) is EnemySpawner spawner)
            spawner.Initialize(PathGrid, HeightField);
        else
            GD.PushWarning("[ProceduralArena] EnemySpawner를 못 찾음 — 경로/지형 정보를 못 넘겼습니다.");
    }

    private void BuildTerrain()
    {
        int res = Mathf.Max(2, Mathf.RoundToInt(ArenaHalfSize * 2f / TerrainStep) + 1);
        float step = ArenaHalfSize * 2f / (res - 1);
        float min = -ArenaHalfSize;

        var heights = new float[res, res];
        for (int zi = 0; zi < res; zi++)
        {
            for (int xi = 0; xi < res; xi++)
            {
                float worldX = min + xi * step;
                float worldZ = min + zi * step;
                heights[xi, zi] = (float)HeightField.SampleHeight(worldX, worldZ);
            }
        }

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // 스무스 그룹을 끄면(UINT32_MAX) 면마다 따로 노멀을 구해서 각지고 딱딱한(faceted)
        // 로우폴리 느낌이 남 — 테라스 지형과 같이 써서 "각진 느낌"을 강조한다.
        st.SetSmoothGroup(uint.MaxValue);

        for (int zi = 0; zi < res - 1; zi++)
        {
            for (int xi = 0; xi < res - 1; xi++)
            {
                Vector3 p00 = CellVertex(xi, zi, min, step, heights);
                Vector3 p10 = CellVertex(xi + 1, zi, min, step, heights);
                Vector3 p01 = CellVertex(xi, zi + 1, min, step, heights);
                Vector3 p11 = CellVertex(xi + 1, zi + 1, min, step, heights);

                // 감김 순서(p00,p11,p10) / (p00,p01,p11)는 평지 근사로 (B-A)x(C-A)가
                // +Y를 향하도록 미리 검산한 순서 — 지형이 y=f(x,z) 단일값 함수라
                // 경사가 있어도 뒤집히지 않는다.
                st.AddVertex(p00);
                st.AddVertex(p11);
                st.AddVertex(p10);

                st.AddVertex(p00);
                st.AddVertex(p01);
                st.AddVertex(p11);
            }
        }

        st.GenerateNormals();
        var mesh = st.Commit();

        var body = new StaticBody3D { Name = "Floor" };
        AddChild(body);

        var meshInstance = new MeshInstance3D { Mesh = mesh };
        meshInstance.SetSurfaceOverrideMaterial(0, GrassMaterial);
        body.AddChild(meshInstance);

        // CreateTrimeshShape()가 만드는 ConcavePolygonShape3D는 기본적으로 삼각형 감김
        // 순서로 정해지는 한쪽 면에서만 충돌을 잡는다(특히 Jolt Physics). winding을 손으로
        // 검산했지만 이 환경에서 시각 확인이 불가능해 확신할 수 없었고, 실제로 플레이어가
        // 지형을 뚫고 무한히 떨어지는 버그로 확인됐다 — BackfaceCollision을 켜서 양면 모두
        // 충돌하게 만들어 winding에 상관없이 항상 막히도록 한다.
        var trimeshShape = mesh.CreateTrimeshShape();
        if (trimeshShape is ConcavePolygonShape3D concaveShape)
            concaveShape.BackfaceCollision = true;
        body.AddChild(new CollisionShape3D { Shape = trimeshShape });
    }

    private static Vector3 CellVertex(int xi, int zi, float min, float step, float[,] heights) =>
        new(min + xi * step, heights[xi, zi], min + zi * step);

    private void BuildBoundaryWalls()
    {
        const float wallHeight = 4f;
        const float wallThickness = 1f;
        float half = ArenaHalfSize;
        float size = half * 2f;

        // 경계 지형이 언덕/골짜기일 수 있으므로, 벽이 가장 높은/가장 낮은 지형 위아래로
        // 여유(TerrainMaxHeight + 2m)를 두고 늘어나게 해서 지형 고저차 때문에 벽 밑으로
        // 빠져나가거나 벽 위로 넘어가는 틈이 생기지 않게 한다.
        float pad = TerrainMaxHeight + 2f;
        float wallBottom = -pad;
        float wallTop = wallHeight + pad;
        float totalHeight = wallTop - wallBottom;
        float centerY = (wallTop + wallBottom) / 2f;

        AddBoundaryWall("WallNorth", new Vector3(0, centerY, -half), new Vector3(size, totalHeight, wallThickness));
        AddBoundaryWall("WallSouth", new Vector3(0, centerY, half), new Vector3(size, totalHeight, wallThickness));
        AddBoundaryWall("WallWest", new Vector3(-half, centerY, 0), new Vector3(wallThickness, totalHeight, size));
        AddBoundaryWall("WallEast", new Vector3(half, centerY, 0), new Vector3(wallThickness, totalHeight, size));
    }

    private void AddBoundaryWall(string name, Vector3 position, Vector3 size)
    {
        var body = new StaticBody3D { Name = name, Position = position };
        AddChild(body);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
    }

    private void BuildObstacles(List<ObstaclePlacement> obstacles)
    {
        var container = new Node3D { Name = "Obstacles" };
        AddChild(container);

        foreach (var o in obstacles)
        {
            float radius = (float)o.Radius;
            float height = radius * 2.2f;
            float groundY = (float)HeightField.SampleHeight(o.X, o.Z);

            var body = new StaticBody3D
            {
                Name = "Obstacle",
                Position = new Vector3((float)o.X, groundY + height / 2f, (float)o.Z),
            };
            container.AddChild(body);

            var mesh = new CylinderMesh { TopRadius = radius * 0.7f, BottomRadius = radius, Height = height };
            var meshInstance = new MeshInstance3D { Mesh = mesh };
            meshInstance.SetSurfaceOverrideMaterial(0, ObstacleMaterial);
            body.AddChild(meshInstance);

            var shape = new CollisionShape3D { Shape = new CylinderShape3D { Radius = radius, Height = height } };
            body.AddChild(shape);
        }
    }
}
