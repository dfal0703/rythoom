using System.Collections.Generic;
using Godot;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 핵앤슬래시 오픈 아레나 — 절차적으로 흩뿌린 장애물 + 청크 기반 고저차 지형을 씬 시작
/// 시 런타임에 생성한다. 기존 battlemap1의 손으로 배치한 디펜스용 벽/코어 구조
/// (폐기됨)를 대체: 맵마다 씬을 새로 그릴 필요 없이 시드만 바뀌면 매 판 다른 배치가
/// 나온다.
///
/// 크기는 기존 battlemap1 플레이 가능 영역(약 52x52) 대비 한 변 기준 4배(제안서
/// 반영 예정)로 잡아 기본값을 200x200(ArenaHalfSize=100)로 둠 — 정확한 배율은
/// 기획 확정 전까지 이 Export 값으로 조정 가능하게 열어둔다.
///
/// 지형은 Core.MapGen.TerrainHeightField(2026-08-13 청크 기반으로 재설계 — 아레나를
/// 청크로 나누고 각 청크에 "단" 높이를 배정한 뒤, 청크 그래프 위에서 MST로 스폰~모든
/// 청크가 도달 가능한 최소한의 "램프" 경계만 골라 완만하게, 나머지는 절벽으로 남기는
/// 방식)로 높이를 구하고, SurfaceTool로 격자 메쉬를 구운 뒤 Mesh.CreateTrimeshShape()로
/// 그 메쉬와 정확히 일치하는 콜리전을 만든다 — 별도 하이트맵 콜리전 리소스를 손으로
/// 맞추다 시각 확인 없이 어긋나는 걸 피하기 위해서다.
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

    /// <summary>지형 메쉬 격자 한 칸의 월드 크기(m) — 작을수록 절벽/램프 경계가 매끈하게
    /// 렌더링되지만 폴리곤 수가 늘어난다. 청크 크기(ChunkSize)와는 별개.</summary>
    [Export] public float TerrainStep = 2f;
    /// <summary>지형을 나누는 청크(방/칸) 한 변의 크기(m) — 이 단위로 높이 "단"이 배정되고,
    /// 절벽/램프도 이 단위 경계에서 생긴다. 너무 작으면 램프 폭이 부족해질 수 있다
    /// (RampHalfWidth가 MaxAdjacentTierJump*HeightStep에 비례해 커지므로).</summary>
    [Export] public float ChunkSize = 10f;
    /// <summary>청크 사이 한 "단" 차이의 높이(m). 절벽 하나의 높이가 대략 이 값(또는 이 값의
    /// 배수, 이완 전 노이즈가 컸다면)이 된다.</summary>
    [Export] public float HeightStep = 3f;
    /// <summary>청크에 배정하는 "단"의 최대 절댓값 — 전체 고저차 범위는 대략
    /// ±(MaxTierMagnitude × HeightStep)이 된다.</summary>
    [Export] public int MaxTierMagnitude = 4;
    /// <summary>인접 청크끼리 허용하는 최대 "단" 차이 — 이걸 넘는 급격한 차이는 이완
    /// (erosion) 패스로 깎여 나간다. 1이면 절벽 하나가 항상 정확히 HeightStep 높이가 되고,
    /// 그만큼 램프 폭도 항상 청크 하나 안에 확실히 들어간다(값을 키우면 절벽이 더 극적으로
    /// 높아질 수 있지만 램프 폭도 넓어져서 ChunkSize와 같이 키워야 함).</summary>
    [Export] public int MaxAdjacentTierJump = 1;
    /// <summary>청크 "단" 배정에 쓰는 저주파 노이즈 스케일 — 클수록 같은 단끼리 뭉친 넓은
    /// 고지대/저지대 덩어리가 생기고(언덕이 완만하고 넓어짐), 작을수록 청크마다 단이
    /// 들쭉날쭉해진다(자잘한 절벽이 많아짐).</summary>
    [Export] public float TerrainNoiseScale = 70f;
    /// <summary>MST가 요구하는 최소 램프 개수(평지 덩어리 수 - 1) 대비 추가로 더 승격할
    /// 보너스 램프 비율 — 평지 덩어리(TerrainNoiseScale이 크거나 아레나가 넓을수록
    /// 많아짐)가 많을수록 보너스 램프도 비례해서 늘어난다. "갈색길이 너무 적다"는
    /// 피드백(2026-08-13)으로 추가했다가, "너무 많고 몰려서 생긴다"는 후속 피드백으로
    /// 0.35→0.15로 낮추고 후보 셔플(TerrainHeightField.BuildConnectivity)을 같이 추가함.
    /// 연결성 자체는 MST가 이미 보장하므로(모든 평지 덩어리에 최소 1개 램프) 이 값은
    /// 순수 여분의 지름길 개수만 늘린다. 0이면 예전처럼 최소 개수만.</summary>
    [Export] public double BonusRampRatio = 0.15;

    /// <summary>플레이어(FpsController)가 오를 수 있는 최대 경사(수평 거리당 높이 차 비율).
    /// 두 군데에 쓰인다: (1) TerrainHeightField가 램프 폭을 계산하는 기준(이 경사 이하로
    /// 만들어야 실제로 걸을 수 있음), (2) BuildTerrain이 걸어서 지나다닐 수 있는 경사를
    /// 갈색으로 칠할 때 쓰는 기준. Enemy는 이제 경사를 무시하므로 이 값과 무관하다.
    /// FpsController.FloorMaxAngleDegrees를 이 비율과 반드시 맞춰야 갈색 표시와 실제로
    /// 오를 수 있는 지형이 어긋나지 않는다.</summary>
    [Export] public double PlayerMaxWalkableSlope = 0.75;

    /// <summary>지형(Floor) 전용 물리 레이어. Enemy는 이 비트를 CollisionMask에서 빼서 지형과는
    /// 충돌하지 않고(경사 무시), 장애물/경계벽(기본 레이어 1)에만 막히게 한다 — 플레이어는
    /// 여전히 지형 위를 걸어야 하므로 이 비트를 CollisionMask에 포함해야 한다(player.tscn).</summary>
    private const uint TerrainCollisionLayer = 2;

    /// <summary>-1이면 매 판 다른 랜덤 시드를 사용. 재현 가능한 테스트가 필요하면 고정값 지정.</summary>
    [Export] public int Seed = -1;
    [Export] public NodePath EnemySpawnerPath = "EnemySpawner";
    /// <summary>"재앙의 군단" 전용 스포너 경로(2026-08-18 사용자 요청) — 기존
    /// EnemySpawner와 별개 노드로 두고, StartActive=false로 시작해 GameManager의
    /// 3분 타이머가 끝나야 스폰을 시작한다(battlemap1.tscn 참고).</summary>
    [Export] public NodePath LegionEnemySpawnerPath = "LegionEnemySpawner";

    /// <summary>맵에서 가장 높은 지형에 소환되는 검은색 제단(2026-08-18 사용자 요청:
    /// "맵에서 가장 높은 지형에 검은색 제단이 소환되게 해줘") — "일반 몬스터 처치"
    /// 목표 달성 뒤 보스 소환 상호작용 지점이 된다(BlackAltar 참고).</summary>
    [Export] public PackedScene? BlackAltarScene;
    /// <summary>가장 높은 지형을 찾을 때 훑는 격자 해상도(한 변당 샘플 수) — 클수록
    /// 정확하지만 느려진다. TerrainHeightField.SampleHeight 자체가 가벼워서(청크
    /// 몇 개 조회) 이 정도 해상도는 씬 로드 한 번에 별 부담이 없다.</summary>
    [Export] public int BlackAltarSearchResolution = 60;
    /// <summary>2026-08-18 사용자 요청: "앞으로 오브젝트를 배치해달라고 말할 때에는
    /// 나무처럼, 모서리나 절벽에 스폰되지 않고 평지에만 스폰되도록 해줘" — 첫
    /// 버전은 격자에서 가장 높은 점을 그냥 골라서 절벽 사면이나 아레나 모서리
    /// (경계벽 바로 옆)에 나기도 했다. 나무(BuildObstacles/ProceduralMapGenerator.
    /// Generate)와 같은 기준(ObstacleMaxSlope, IsNearCliffEdge)을 재사용해서 후보를
    /// 걸러낸 다음, 그중에서 가장 높은 곳을 고른다.</summary>
    [Export] public double BlackAltarMaxSlope = 0.15;
    [Export] public float BlackAltarCliffMargin = 3f;
    /// <summary>아레나 경계(경계벽)에서 이 거리 안쪽인 후보는 제외 — 모서리에 붙어
    /// 나는 것도 "모서리 스폰"으로 취급.</summary>
    [Export] public float BlackAltarBoundaryMargin = 8f;

    /// <summary>평지 색(잔디). 걸어서 지나다닐 수 있는 경사는 BuildTerrain이 정점 색으로
    /// DirtColor를 덮어써서 갈색으로 표시한다 — 별도 셰이더/텍스처 없이 정점 색만 쓰는
    /// 이유는 리소스를 최대한 아끼기 위해서(추가 텍스처 메모리 없음, 빌드 시 1회 계산,
    /// 프레임당 비용 없음).</summary>
    private static readonly Color GrassColor = new(0.29f, 0.5f, 0.22f);
    /// <summary>걸어서 오를 수 있는 경사(흙길) 색 — 사용자 피드백으로 좀 더 진하게 조정
    /// (2026-08-13, 기존 0.45/0.32/0.16보다 어둡고 채도 짙은 갈색).</summary>
    private static readonly Color DirtColor = new(0.33f, 0.21f, 0.10f);
    /// <summary>걸을 수 없을 만큼 가파른 절벽(경계면) 색 — 예전엔 이 경우도 그냥
    /// GrassColor로 남아서 절벽이 평지랑 똑같은 색으로 보여 "층 경계가 안 보인다"는
    /// 피드백을 받았다(2026-08-13). 잔디/흙보다 확실히 어둡고 채도 낮은 색으로 강한
    /// 대비를 준다.</summary>
    private static readonly Color CliffColor = new(0.16f, 0.15f, 0.14f);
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

    /// <summary>장애물(나무) 빌보드 텍스처 — Y축 고정 빌보드(FixedY)로 세워 붙여서 카메라를
    /// 향해 좌우로만 회전하고 나무처럼 똑바로 서 있게 한다(사람/몬스터용 전방향
    /// 빌보드와 다름, SpriteBillboard.ApplyTo 참고).</summary>
    private static readonly Texture2D TreeTexture = GD.Load<Texture2D>("res://resources/sprite/map object/tree_sprite.png");

    public ArenaPathGrid PathGrid { get; private set; } = null!;
    public TerrainHeightField HeightField { get; private set; } = null!;

    public override void _Ready()
    {
        int seed = Seed >= 0 ? Seed : (int)GD.Randi();
        HeightField = new TerrainHeightField(seed, ArenaHalfSize, ChunkSize, HeightStep, MaxTierMagnitude,
            MaxAdjacentTierJump, PlayerMaxWalkableSlope, SafeZoneRadius, TerrainNoiseScale, BonusRampRatio);

        var generator = new ProceduralMapGenerator(ArenaHalfSize, SafeZoneRadius, MinObstacleSpacing, ObstacleRadius);
        // 나무 캐노피(빌보드 스프라이트)의 시각적 절반 폭 — BuildObstacles와 동일한 공식
        // (radius*2.2f가 높이, 거기에 TreeVisualScale을 곱한 게 스프라이트 세로/가로 크기).
        // 이 폭만큼 절벽 경계에서 떨어뜨려야 캐노피가 절벽에 걸쳐 보이지 않는다.
        float treeVisualHalfWidth = ObstacleRadius * 2.2f * TreeVisualScale / 2f;
        var obstacles = generator.Generate(seed, ObstacleCount, HeightField, ObstacleMaxSlope, treeVisualHalfWidth);

        BuildTerrain();
        BuildBoundaryWalls();
        BuildObstacles(obstacles);
        SpawnBlackAltar();

        PathGrid = ArenaPathGrid.Build(ArenaHalfSize, obstacles);

        InitializeSpawner(EnemySpawnerPath);
        InitializeSpawner(LegionEnemySpawnerPath);
    }

    /// <summary>2026-08-18 "재앙의 군단" 추가로 스포너가 두 개(기존/재앙의 군단)가
    /// 됐다 — 둘 다 같은 PathGrid/HeightField가 필요해서 공용 헬퍼로 뺐다.</summary>
    private void InitializeSpawner(NodePath path)
    {
        if (HasNode(path) && GetNode(path) is EnemySpawner spawner)
            spawner.Initialize(PathGrid, HeightField);
        else
            GD.PushWarning($"[ProceduralArena] EnemySpawner를 못 찾음({path}) — 경로/지형 정보를 못 넘겼습니다.");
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

        // 격자점(정점) 하나당 색을 하나만 정해서(주변 삼각형들의 정확한 경사 기준 색을
        // 가중 평균) 써야 정점 색이 삼각형 경계를 넘어 자연스럽게 섞인다 — 예전엔
        // 삼각형마다 세 꼭짓점에 똑같은 색을 찍어서(비인덱스 메쉬라 이웃 삼각형과 정점을
        // 공유하지도 않음) 경계가 뚝뚝 끊기는 완전 하드엣지였다(2026-08-13 사용자 요청으로
        // 보간 추가). 여전히 QuadTriangleSlopes(실제 삼각형 법선 기준 경사)로 각 삼각형의
        // "정답" 색을 구한 다음 평균만 내므로, "갈색 = 실제로 걸을 수 있는 곳"이라는
        // 정확도는 유지하면서 경계에서만 부드럽게 섞인다.
        //
        // 단순 개수 평균은 흙길/절벽처럼 폭이 격자 한 칸뿐인 얇은 띠를 거의 다
        // 잔디색으로 희석시켜버렸다(그 띠의 정점은 전부 이웃 잔디 삼각형과도 맞닿아
        // 있어서) — "기존 색이 너무 연해졌다"는 피드백(2026-08-13)을 받고, 정보가 많은
        // (드물지만 중요한) 색일수록 가중치를 높여서 평균이 그쪽으로 더 쏠리게 했다.
        var colorSum = new Color[res, res];
        var weightSum = new float[res, res];

        void Accumulate(int xi, int zi, Color color)
        {
            float weight = ColorBlendWeight(color);
            colorSum[xi, zi] += color * weight;
            weightSum[xi, zi] += weight;
        }

        for (int zi = 0; zi < res - 1; zi++)
        {
            for (int xi = 0; xi < res - 1; xi++)
            {
                var (slopeA, slopeB) = TerrainHeightField.QuadTriangleSlopes(
                    heights[xi, zi], heights[xi + 1, zi], heights[xi, zi + 1], heights[xi + 1, zi + 1], step);
                Color colorA = TriangleColor(slopeA);
                Color colorB = TriangleColor(slopeB);

                // Ta=(p00,p11,p10)
                Accumulate(xi, zi, colorA);
                Accumulate(xi + 1, zi + 1, colorA);
                Accumulate(xi + 1, zi, colorA);
                // Tb=(p00,p01,p11)
                Accumulate(xi, zi, colorB);
                Accumulate(xi, zi + 1, colorB);
                Accumulate(xi + 1, zi + 1, colorB);
            }
        }

        var vertexColor = new Color[res, res];
        for (int zi = 0; zi < res; zi++)
            for (int xi = 0; xi < res; xi++)
                vertexColor[xi, zi] = weightSum[xi, zi] > 0f ? colorSum[xi, zi] / weightSum[xi, zi] : GrassColor;

        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        // 스무스 그룹을 끄면(UINT32_MAX) 면마다 따로 노멀을 구해서 각지고 딱딱한(faceted)
        // 로우폴리 느낌이 남 — 테라스 지형과 같이 써서 "각진 느낌"을 강조한다. 노멀에만
        // 영향을 주고 정점 색 보간과는 무관하다.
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
                st.SetColor(vertexColor[xi, zi]);
                st.AddVertex(p00);
                st.SetColor(vertexColor[xi + 1, zi + 1]);
                st.AddVertex(p11);
                st.SetColor(vertexColor[xi + 1, zi]);
                st.AddVertex(p10);

                st.SetColor(vertexColor[xi, zi]);
                st.AddVertex(p00);
                st.SetColor(vertexColor[xi, zi + 1]);
                st.AddVertex(p01);
                st.SetColor(vertexColor[xi + 1, zi + 1]);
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

    /// <summary>격자로 HeightField.SampleHeight를 훑어 "평지"(나무와 같은 기준 —
    /// BlackAltarMaxSlope 이하 경사, 절벽 경계에서 BlackAltarCliffMargin 이상 떨어짐,
    /// 아레나 경계에서 BlackAltarBoundaryMargin 이상 안쪽) 중 가장 높은 지점을 찾고,
    /// 거기에 BlackAltarScene(기본 res://scenes/black_altar.tscn)을 소환한다.
    /// TerrainHeightField에 "가장 높은 점" 조회가 따로 없어서 여기서 직접 스캔한다.</summary>
    private void SpawnBlackAltar()
    {
        var scene = BlackAltarScene ?? GD.Load<PackedScene>("res://scenes/black_altar.tscn");
        var (x, z, y) = FindHighestFlatPoint();

        var altar = scene.Instantiate<Node3D>();
        AddChild(altar);
        altar.GlobalPosition = new Vector3((float)x, (float)y, (float)z);
        GD.Print($"[ProceduralArena] 검은색 제단 소환 위치: ({x:F1}, {y:F1}, {z:F1})");
    }

    /// <summary>평지 조건(경사/절벽/경계 마진)을 만족하는 후보 중 가장 높은 지점을
    /// 찾는다 — 조건을 만족하는 후보가 하나도 없으면(극단적인 지형 파라미터 등) 그
    /// 조건 없이 그냥 가장 높은 점으로 대체한다(아예 안 만드는 것보다는 낫다).</summary>
    private (double X, double Z, double Y) FindHighestFlatPoint()
    {
        var flat = FindHighestPoint(requireFlat: true);
        if (flat is { } found)
            return found;

        GD.PushWarning("[ProceduralArena] 평지 조건을 만족하는 제단 자리를 못 찾음 — 조건 없이 최고점으로 대체합니다.");
        return FindHighestPoint(requireFlat: false)!.Value;
    }

    private (double X, double Z, double Y)? FindHighestPoint(bool requireFlat)
    {
        int resolution = Mathf.Max(1, BlackAltarSearchResolution);
        double step = ArenaHalfSize * 2.0 / resolution;
        double innerBound = ArenaHalfSize - BlackAltarBoundaryMargin;
        double bestHeight = double.NegativeInfinity;
        double bestX = 0.0, bestZ = 0.0;
        bool found = false;

        for (int zi = 0; zi <= resolution; zi++)
        {
            for (int xi = 0; xi <= resolution; xi++)
            {
                double worldX = -ArenaHalfSize + xi * step;
                double worldZ = -ArenaHalfSize + zi * step;

                if (requireFlat)
                {
                    if (System.Math.Abs(worldX) > innerBound || System.Math.Abs(worldZ) > innerBound)
                        continue;
                    if (HeightField.SlopeAt(worldX, worldZ) > BlackAltarMaxSlope)
                        continue;
                    if (HeightField.IsNearCliffEdge(worldX, worldZ, BlackAltarCliffMargin))
                        continue;
                }

                double h = HeightField.SampleHeight(worldX, worldZ);
                if (h <= bestHeight)
                    continue;
                bestHeight = h;
                bestX = worldX;
                bestZ = worldZ;
                found = true;
            }
        }

        if (!found)
            return null;

        return (bestX, bestZ, bestHeight);
    }

    private Color TriangleColor(double slope)
    {
        if (slope <= FlatSlopeEpsilon) return GrassColor;
        if (slope <= PlayerMaxWalkableSlope) return DirtColor;
        return CliffColor;
    }

    /// <summary>정점 색 가중 평균(BuildTerrain)에서 이 색이 얼마나 "이길지" — 잔디는
    /// 어디에나 있는 기본값이라 가중치를 낮게, 흙길/절벽은 정보량이 많은(드물지만
    /// 중요한) 색이라 높게 잡아서, 섞이는 경계에서도 이쪽 색이 더 진하게 남는다.</summary>
    private float ColorBlendWeight(Color color)
    {
        if (color == CliffColor) return 3f;
        if (color == DirtColor) return 2f;
        return 1f; // GrassColor
    }

    private void BuildBoundaryWalls()
    {
        const float wallHeight = 4f;
        const float wallThickness = 1f;
        float half = ArenaHalfSize;
        float size = half * 2f;

        // 경계 지형이 언덕/골짜기일 수 있으므로, 벽이 가장 높은/가장 낮은 지형 위아래로
        // 여유(±MaxTierMagnitude*HeightStep + 2m)를 두고 늘어나게 해서 지형 고저차 때문에
        // 벽 밑으로 빠져나가거나 벽 위로 넘어가는 틈이 생기지 않게 한다.
        float pad = MaxTierMagnitude * HeightStep + 2f;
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

    /// <summary>충돌 반경(장애물 회피/스폰 검증 기준, ArenaPathGrid)에 곱하는 배율이 아니라
    /// 나무 "그림" 자체를 더 크게 그리는 배율 — 콜리전(CylinderShape3D)은 그대로 두고
    /// 시각적으로만 2배 키운다(사용자 요청, 3배는 너무 커서 축소). 밑동은 계속 지면에
    /// 붙어있어야 하므로 나무가 위로만 자라난 것처럼 보이도록 스프라이트를 그만큼 위로
    /// 올린다(BuildObstacles 참고).</summary>
    private const float TreeVisualScale = 2f;

    /// <summary>장애물은 나무 빌보드 스프라이트로 그리고, 충돌은 예전 원통 메쉬와 같은
    /// 크기의 보이지 않는 CylinderShape3D로 그대로 유지한다(시각과 충돌을 분리) — 스폰
    /// 검증(ArenaPathGrid)이나 장애물 회피 판정은 이 반경 기준 그대로라 바뀌는 게 없다.
    /// 스프라이트 세로 크기(PixelSize)는 예전 원통 높이(radius*2.2)에 TreeVisualScale을
    /// 곱해서 정하고, 밑동이 지면에서 뜨지 않도록 그만큼 위로 옮겨 붙인다.</summary>
    private void BuildObstacles(List<ObstaclePlacement> obstacles)
    {
        var container = new Node3D { Name = "Obstacles" };
        AddChild(container);

        foreach (var o in obstacles)
        {
            float radius = (float)o.Radius;
            float height = radius * 2.2f;
            float visualHeight = height * TreeVisualScale;
            float groundY = (float)HeightField.SampleHeight(o.X, o.Z);

            var body = new StaticBody3D
            {
                Name = "Obstacle",
                Position = new Vector3((float)o.X, groundY + height / 2f, (float)o.Z),
            };
            container.AddChild(body);

            var icon = new Sprite3D
            {
                PixelSize = visualHeight / TreeTexture.GetWidth(),
                // 밑동을 body 기준 지면 높이(local Y = -height/2)에 맞춰 고정하고 위로만 자라게.
                Position = new Vector3(0f, height * (TreeVisualScale - 1f) / 2f, 0f),
            };
            SpriteBillboard.ApplyTo(icon, TreeTexture, billboard: BaseMaterial3D.BillboardModeEnum.FixedY);
            body.AddChild(icon);

            var shape = new CollisionShape3D { Shape = new CylinderShape3D { Radius = radius, Height = height } };
            body.AddChild(shape);
        }
    }
}
