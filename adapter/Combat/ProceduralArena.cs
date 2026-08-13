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
    /// <summary>나무 등 장애물이 놓일 수 있는 최대 경사 — 이보다 가파른 사면에는 배치 후보에서
    /// 제외한다(2026-08-13 사용자 요청: "나무는 평지 지형에만"). PlayerMaxWalkableSlope보다
    /// 훨씬 엄격하게 잡아서 "걸을 순 있지만 완전히 평평하진 않은" 비탈에도 나무가 나지
    /// 않게 한다.</summary>
    [Export] public double ObstacleMaxSlope = 0.15;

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
    /// <summary>지형 높이를 이 간격으로 반올림해서 계단(테라스) 모양으로 만든다 — 둥근
    /// 곡면 대신 평평한 단과 급격한 턱으로 각진 느낌을 낸다. 0이면 테라스 없이 매끈한 원래 곡면.</summary>
    [Export] public float TerraceStep = 3f;
    /// <summary>언덕 지역/평지 지역을 나누는 마스크 노이즈의 스케일 — 개별 언덕(TerrainNoiseScale)보다
    /// 훨씬 크게 잡아야 "지도 한 켠은 아예 평지" 같은 넓은 구간이 생긴다.</summary>
    [Export] public float FlatRegionNoiseScale = 90f;
    /// <summary>0~1. 이 값보다 낮은 마스크 노이즈 구간은 완전한 평지로 눌린다 — 클수록
    /// 지도에서 평지가 차지하는 비중이 커진다.</summary>
    [Export] public double FlatRegionThreshold = 0.35;

    /// <summary>플레이어(FpsController)가 오를 수 있는 최대 경사(수평 거리당 높이 차 비율).
    /// 두 군데에 쓰인다: (1) TerrainHeightField가 지형 생성 시 이 경사보다 가팔라 스폰
    /// 지점에서 못 올라가는 봉우리/구덩이가 없도록 연결성을 보정하는 기준, (2) BuildTerrain이
    /// 걸어서 지나다닐 수 있는 경사를 갈색으로 칠할 때 쓰는 기준. Enemy는 이제 경사를
    /// 무시하므로 이 값과 무관하다.
    ///
    /// 원래 1.0(45도, CharacterBody3D 기본 floor_max_angle)이었는데 "갈색길이 남발된다"는
    /// 피드백(2026-08-13)으로 0.75(≈36.9도)로 낮춤 — 완만한 언덕만 자연스럽게 걸어 오를 수
    /// 있게 하고, 나머지 가파른 사면은 절벽(잔디색, 실제로 못 오름)으로 남긴다. 그래도 모든
    /// 봉우리엔 EnsurePeakConnectivity가 강제로 뚫어주는 곧은 램프 길이 최소 하나씩은
    /// 남으므로 "완전히 못 올라가는 언덕"은 없다.
    ///
    /// 0.5까지 더 낮춰보려 했으나 실측 결과 EnsurePeakConnectivity의 연결성 보정 알고리즘이
    /// 0.7 근처부터 급격히 무너지는 걸 확인했다(정점 근사 그래프가 "우회로로 이미
    /// 연결됨"이라 잘못 판단해 실제로는 못 걷는 칸 수천 개를 방치하는 근본적인 한계 —
    /// 칸 단위 Kruskal로 보완을 시도했지만 새로운 버그만 늘어 시간 관계상 보류함). 0.8까지는
    /// 20개 시드 기준 99%+ 연결이 유지되고 0.75도 97~99%로 실사용에 지장 없는 수준이라 이
    /// 값으로 타협 — 더 낮추고 싶다면 EnsurePeakConnectivity를 칸(quad) 단위로 다시 설계해야
    /// 한다(정점-변 근사 자체를 버려야 함). FpsController.FloorMaxAngleDegrees를 이 비율과
    /// 반드시 맞춰야 갈색 표시와 실제로 오를 수 있는 지형이 어긋나지 않는다.</summary>
    [Export] public double PlayerMaxWalkableSlope = 0.75;

    /// <summary>지형(Floor) 전용 물리 레이어. Enemy는 이 비트를 CollisionMask에서 빼서 지형과는
    /// 충돌하지 않고(경사 무시), 장애물/경계벽(기본 레이어 1)에만 막히게 한다 — 플레이어는
    /// 여전히 지형 위를 걸어야 하므로 이 비트를 CollisionMask에 포함해야 한다(player.tscn).</summary>
    private const uint TerrainCollisionLayer = 2;

    /// <summary>-1이면 매 판 다른 랜덤 시드를 사용. 재현 가능한 테스트가 필요하면 고정값 지정.</summary>
    [Export] public int Seed = -1;
    [Export] public NodePath EnemySpawnerPath = "EnemySpawner";

    /// <summary>평지 색(잔디). 걸어서 지나다닐 수 있는 경사는 BuildTerrain이 정점 색으로
    /// DirtColor를 덮어써서 갈색으로 표시한다 — 별도 셰이더/텍스처 없이 정점 색만 쓰는
    /// 이유는 리소스를 최대한 아끼기 위해서(추가 텍스처 메모리 없음, 빌드 시 1회 계산,
    /// 프레임당 비용 없음).</summary>
    private static readonly Color GrassColor = new(0.29f, 0.5f, 0.22f);
    /// <summary>걸어서 오를 수 있는 경사(흙길) 색.</summary>
    private static readonly Color DirtColor = new(0.45f, 0.32f, 0.16f);
    /// <summary>이보다 완만한 경사는 "평지"로 보고 잔디색을 유지한다 — 부동소수점 노이즈로
    /// 생기는 미세한 기울기까지 갈색으로 칠하지 않기 위한 여유.</summary>
    private const float FlatSlopeEpsilon = 0.05f;

    private static readonly StandardMaterial3D GrassMaterial = new()
    {
        AlbedoColor = Colors.White,
        // 정점 색(Dirt/Grass)을 그대로 알베도로 써서 셰이더 없이 지형에 색을 칠한다.
        VertexColorUseAsAlbedo = true,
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
            TerraceStep, FlatRegionNoiseScale, FlatRegionThreshold, ArenaHalfSize, PlayerMaxWalkableSlope, TerrainStep);

        var generator = new ProceduralMapGenerator(ArenaHalfSize, SafeZoneRadius, MinObstacleSpacing, ObstacleRadius);
        var obstacles = generator.Generate(seed, ObstacleCount, HeightField, ObstacleMaxSlope);

        BuildTerrain();
        BuildBoundaryWalls();
        BuildObstacles(obstacles);

        PathGrid = ArenaPathGrid.Build(ArenaHalfSize, obstacles);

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

                // TerrainHeightField의 연결성 보정과 똑같은 공식(실제 삼각형 법선 기준
                // 경사)으로 칠해야 "갈색으로 보이는 곳 = 실제로 걸을 수 있는 곳"이 어긋나지
                // 않는다 — 단순 모서리 높이차 비교는 대각으로 뒤틀린 칸에서 실제보다 완만하게
                // 보일 수 있다(2026-08-13 실측으로 확인됨).
                var (slopeA, slopeB) = TerrainHeightField.QuadTriangleSlopes(
                    heights[xi, zi], heights[xi + 1, zi], heights[xi, zi + 1], heights[xi + 1, zi + 1], step);
                Color colorA = TriangleColor(slopeA);
                Color colorB = TriangleColor(slopeB);

                // 감김 순서(p00,p11,p10) / (p00,p01,p11)는 평지 근사로 (B-A)x(C-A)가
                // +Y를 향하도록 미리 검산한 순서 — 지형이 y=f(x,z) 단일값 함수라
                // 경사가 있어도 뒤집히지 않는다.
                st.SetColor(colorA);
                st.AddVertex(p00);
                st.SetColor(colorA);
                st.AddVertex(p11);
                st.SetColor(colorA);
                st.AddVertex(p10);

                st.SetColor(colorB);
                st.AddVertex(p00);
                st.SetColor(colorB);
                st.AddVertex(p01);
                st.SetColor(colorB);
                st.AddVertex(p11);
            }
        }

        st.GenerateNormals();
        var mesh = st.Commit();

        // Enemy는 CollisionMask에서 이 레이어를 빼서 지형과 충돌하지 않는다(경사 무시 이동) —
        // 장애물/경계벽은 기본 레이어 1에 그대로 둬서 Enemy가 계속 부딪히게 한다.
        var body = new StaticBody3D { Name = "Floor", CollisionLayer = TerrainCollisionLayer };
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

    private Color TriangleColor(double slope) =>
        slope > FlatSlopeEpsilon && slope <= PlayerMaxWalkableSlope ? DirtColor : GrassColor;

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
