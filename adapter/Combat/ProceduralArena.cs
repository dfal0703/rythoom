using System.Collections.Generic;
using Godot;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 핵앤슬래시 오픈 아레나 — 절차적으로 흩뿌린 장애물과 청크 기반 고저차 지형을 씬
/// 시작 시 런타임에 생성한다. 시드만 바뀌면 매 판 다른 배치가 나온다.
///
/// 지형은 Core.MapGen.TerrainHeightField가 청크 단위로 높이 "단"을 배정하고 MST로
/// 모든 청크가 도달 가능한 최소한의 "램프" 경계만 완만하게 남기고 나머지는 절벽으로
/// 두는 방식으로 높이를 구한다. SurfaceTool로 격자 메쉬를 구운 뒤
/// Mesh.CreateTrimeshShape()로 그 메쉬와 정확히 일치하는 콜리전을 만든다.
/// </summary>
public partial class ProceduralArena : Node3D
{
	[Export] public float ArenaHalfSize = 100f;
	[Export] public float SafeZoneRadius = 10f;
	[Export] public float MinObstacleSpacing = 6f;
	[Export] public float ObstacleRadius = 1.2f;
	[Export] public int ObstacleCount = 160;
	/// <summary>나무 등 장애물이 놓일 수 있는 최대 경사 — 이보다 가파른 곳은 배치
	/// 후보에서 제외한다. PlayerMaxWalkableSlope보다 엄격하게 잡아 완전히 평평하지
	/// 않은 비탈에는 나무가 나지 않게 한다.</summary>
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
	/// <summary>MST 최소 램프 개수(평지 덩어리 수 - 1)에 추가로 더 승격할 보너스 비율 —
	/// 평지 덩어리가 많을수록(TerrainNoiseScale이 크거나 아레나가 넓을수록) 비례해서
	/// 늘어난다. 연결성 자체는 MST가 이미 보장하므로 이 값은 순수 여분의 지름길
	/// 개수만 늘린다. 0이면 최소 개수만 생성.</summary>
	[Export] public double BonusRampRatio = 0.15;

	/// <summary>플레이어가 오를 수 있는 최대 경사(수평 거리당 높이 차 비율) — 램프 폭
	/// 계산 기준이자 BuildTerrain이 갈색으로 칠하는 기준이다. Enemy는 경사를 무시해
	/// 무관하다. FpsController.FloorMaxAngleDegrees를 이 비율과 반드시 맞춰야 갈색
	/// 표시와 실제로 오를 수 있는 지형이 어긋나지 않는다.</summary>
	[Export] public double PlayerMaxWalkableSlope = 0.75;

	/// <summary>지형(Floor) 전용 물리 레이어. Enemy는 이 비트를 CollisionMask에서 빼서 지형과는
	/// 충돌하지 않고(경사 무시), 장애물/경계벽(기본 레이어 1)에만 막히게 한다 — 플레이어는
	/// 여전히 지형 위를 걸어야 하므로 이 비트를 CollisionMask에 포함해야 한다(player.tscn).</summary>
	private const uint TerrainCollisionLayer = 2;

	/// <summary>-1이면 매 판 다른 랜덤 시드를 사용. 재현 가능한 테스트가 필요하면 고정값 지정.</summary>
	[Export] public int Seed = -1;
	[Export] public NodePath EnemySpawnerPath = "EnemySpawner";
	/// <summary>"재앙의 군단" 전용 스포너 경로 — 기존 EnemySpawner와 별개 노드로 두고,
	/// StartActive=false로 시작해 GameManager 타이머가 끝나야 스폰을 시작한다.</summary>
	[Export] public NodePath LegionEnemySpawnerPath = "LegionEnemySpawner";

	/// <summary>맵에서 가장 높은 지형에 소환되는 검은색 제단 — "일반 몬스터 처치" 목표
	/// 달성 뒤 보스 소환 상호작용 지점이 된다(BlackAltar 참고).</summary>
	[Export] public PackedScene? BlackAltarScene;
	/// <summary>가장 높은 지형을 찾을 때 훑는 격자 해상도(한 변당 샘플 수) — 클수록
	/// 정확하지만 느려진다.</summary>
	[Export] public int BlackAltarSearchResolution = 60;
	/// <summary>제단 후보지를 고를 때 나무 배치와 같은 기준(ObstacleMaxSlope,
	/// IsNearCliffEdge)을 재사용해 절벽 사면이나 아레나 모서리를 피한 뒤, 그중
	/// 가장 높은 곳을 고른다.</summary>
	[Export] public double BlackAltarMaxSlope = 0.15;
	[Export] public float BlackAltarCliffMargin = 3f;
	/// <summary>아레나 경계(경계벽)에서 이 거리 안쪽인 후보는 제외 — 모서리에 붙어
	/// 나는 것도 "모서리 스폰"으로 취급.</summary>
	[Export] public float BlackAltarBoundaryMargin = 8f;

	/// <summary>스탯 제단·보물 상자 같은 소품 배치의 공용 평지 규칙. 소품이 차지하는 원 전체가 평지 한 층
	/// 안에 들어와야 하므로 중심과 원 둘레 PropRingSamples곳의 경사/높이를 모두 검사하고, 절벽·나무와
	/// 겹치지 않게 한다(PropTreeMargin은 나무와의 최소 간격에 더하는 여유).</summary>
	[Export] public double PropMaxSlope = 0.05;
	/// <summary>원 둘레의 높이가 중심과 이 값(m) 넘게 다르면 후보에서 뺀다 — 원이 층 경계에 걸치지 않게.</summary>
	[Export] public double PropMaxHeightVariation = 0.2;
	[Export] public float PropBoundaryMargin = 12f;

	private const int PropPlacementAttempts = 6000;
	private const int PropRingSamples = 8;
	private const float PropTreeMargin = 0.5f;

	/// <summary>맵에 흩어 놓는 스탯 제단(StatAltar)의 개수와 간격. 플레이어 스폰 지점(원점)에서
	/// StatAltarSpawnClearance만큼은 떨어뜨려 시작하자마자 제단 위에 서 있지 않게 한다.</summary>
	[Export] public int StatAltarCount = 6;
	[Export] public float StatAltarRadius = 3.5f;
	[Export] public float StatAltarSpawnClearance = 25f;
	[Export] public float StatAltarMinSpacing = 35f;
	[Export] public float StatAltarBlackAltarClearance = 20f;

	/// <summary>맵에 흩어 놓는 보물 상자(TreasureChest)의 개수와 간격 — 제단/검은색 제단과도
	/// TreasureChestAltarClearance 이상 떨어뜨린다. TreasureChestRadius는 상자가 차지하는 평지 원 반지름.</summary>
	[Export] public int TreasureChestCount = 10;
	[Export] public float TreasureChestRadius = 1.2f;
	[Export] public float TreasureChestSpawnClearance = 15f;
	[Export] public float TreasureChestMinSpacing = 22f;
	[Export] public float TreasureChestAltarClearance = 12f;

	/// <summary>맵에 흩어 놓는 체력 회복의 샘(HealingSpring)의 개수와 간격 — 검은색 제단·스탯 제단·상자와도
	/// HealingSpringClearance(샘/제단 반경에 더하는 여유) 이상 떨어뜨린다.</summary>
	[Export] public int HealingSpringCount = 4;
	[Export] public float HealingSpringRadius = 3f;
	[Export] public float HealingSpringSpawnClearance = 20f;
	[Export] public float HealingSpringMinSpacing = 45f;
	[Export] public float HealingSpringClearance = 8f;

	/// <summary>숲 맵의 지형 기믹 — 독가시 덤불(PoisonThornBush)의 개수와 간격. 0이면 이 맵에는 덤불이 없다. 시작
	/// 지점에서 PoisonBushSpawnClearance 이상, 다른 오브젝트(제단·샘·상자)와는 반경에 PoisonBushClearance를 더한 거리
	/// 이상 떨어뜨려 상호작용 자리를 덮지 않게 한다.</summary>
	[Export] public int PoisonBushCount = 28;
	[Export] public float PoisonBushRadius = 2f;
	[Export] public float PoisonBushSpawnClearance = 14f;
	[Export] public float PoisonBushMinSpacing = 16f;
	[Export] public float PoisonBushClearance = 4f;

	/// <summary>평지 색(잔디) — 걸을 수 있는 경사는 DirtColor로 덮어써 갈색으로
	/// 표시한다. 셰이더/텍스처 없이 정점 색만 써서 리소스를 아낀다.</summary>
	private static readonly Color GrassColor = new(0.29f, 0.5f, 0.22f);
	/// <summary>걸어서 오를 수 있는 경사(흙길) 색.</summary>
	private static readonly Color DirtColor = new(0.52f, 0.34f, 0.16f);
	/// <summary>걸을 수 없을 만큼 가파른 절벽(경계면) 색 — 잔디/흙보다 확실히 어둡고
	/// 채도 낮게 잡아 층 경계가 뚜렷하게 보이게 한다.</summary>
	private static readonly Color CliffColor = new(0.08f, 0.075f, 0.07f);
	/// <summary>이보다 완만한 경사는 "평지"로 보고 잔디색을 유지한다 — 부동소수점 노이즈로
	/// 생기는 미세한 기울기까지 갈색으로 칠하지 않기 위한 여유.</summary>
	private const float FlatSlopeEpsilon = 0.05f;
	/// <summary>정점 색 경계의 선명도 — 1이면 선형 보간(경계가 넓게 번짐), 클수록
	/// 우세한 색 쪽으로 빠르게 수렴해 섞여 보이는 폭이 좁아진다. 정확히 50:50인
	/// 지점만 항상 50:50으로 남아 완전한 하드엣지는 아니다.</summary>
	private const float ColorBlendSharpness = 8f;

	private static readonly StandardMaterial3D GrassMaterial = new()
	{
		AlbedoColor = Colors.White,
		// 정점 색(Dirt/Grass)을 그대로 알베도로 써서 셰이더 없이 지형에 색을 칠한다.
		VertexColorUseAsAlbedo = true,
		Roughness = 1.0f,
		// 감김 순서가 뒤집혀도 안 보이는 면이 생기지 않도록 양면 렌더링으로 안전장치를 둔다.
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
		Vector2 blackAltarXZ = SpawnBlackAltar();
		var altarPositions = SpawnStatAltars(obstacles, seed, blackAltarXZ);
		var chestPositions = SpawnTreasureChests(obstacles, seed, blackAltarXZ, altarPositions);
		var springPositions = SpawnHealingSprings(obstacles, seed, blackAltarXZ, altarPositions, chestPositions);
		SpawnPoisonBushes(obstacles, seed, blackAltarXZ, altarPositions, chestPositions, springPositions);

		PathGrid = ArenaPathGrid.Build(ArenaHalfSize, obstacles);

		InitializeSpawner(EnemySpawnerPath);
		InitializeSpawner(LegionEnemySpawnerPath);
	}

	/// <summary>여러 스포너(기존/재앙의 군단)가 같은 PathGrid/HeightField로 초기화되도록
	/// 묶은 공용 헬퍼.</summary>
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

		// 격자점(정점) 하나당 색을 하나만 정해서(주변 삼각형들의 슬로프 기준 색을
		// 가중 평균) 정점 색이 삼각형 경계를 넘어 자연스럽게 섞이게 한다.
		// QuadTriangleSlopes(실제 삼각형 법선 기준 경사)로 구한 "정답" 색을 평균만
		// 내므로 "갈색 = 실제로 걸을 수 있는 곳"이라는 정확도는 유지된다.
		//
		// 색을 바로 섞지 않고 색상별 가중치 합을 따로 쌓아뒀다가, 정규화된 비율에
		// ColorBlendSharpness 지수를 씌운 뒤에 섞는다 — 흙길/절벽처럼 폭이 격자
		// 한 칸뿐인 얇은 띠도 순색에 가깝게 남도록 정보량이 많은 색일수록 가중치를
		// 높였다(ColorBlendWeight).
		var grassWeight = new float[res, res];
		var dirtWeight = new float[res, res];
		var cliffWeight = new float[res, res];

		void Accumulate(int xi, int zi, Color color)
		{
			float weight = ColorBlendWeight(color);
			if (color == CliffColor) cliffWeight[xi, zi] += weight;
			else if (color == DirtColor) dirtWeight[xi, zi] += weight;
			else grassWeight[xi, zi] += weight;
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
		{
			for (int xi = 0; xi < res; xi++)
			{
				float wg = grassWeight[xi, zi], wd = dirtWeight[xi, zi], wc = cliffWeight[xi, zi];
				float total = wg + wd + wc;
				if (total <= 0f)
				{
					vertexColor[xi, zi] = GrassColor;
					continue;
				}

				float sg = Mathf.Pow(wg / total, ColorBlendSharpness);
				float sd = Mathf.Pow(wd / total, ColorBlendSharpness);
				float sc = Mathf.Pow(wc / total, ColorBlendSharpness);
				float sTotal = sg + sd + sc;

				vertexColor[xi, zi] = (GrassColor * sg + DirtColor * sd + CliffColor * sc) / sTotal;
			}
		}

		var st = new SurfaceTool();
		st.Begin(Mesh.PrimitiveType.Triangles);
		// 스무스 그룹을 끄면(UINT32_MAX) 면마다 노멀을 따로 구해 각진 로우폴리 느낌이
		// 난다. 노멀에만 영향을 주고 정점 색 보간과는 무관하다.
		st.SetSmoothGroup(uint.MaxValue);

		for (int zi = 0; zi < res - 1; zi++)
		{
			for (int xi = 0; xi < res - 1; xi++)
			{
				Vector3 p00 = CellVertex(xi, zi, min, step, heights);
				Vector3 p10 = CellVertex(xi + 1, zi, min, step, heights);
				Vector3 p01 = CellVertex(xi, zi + 1, min, step, heights);
				Vector3 p11 = CellVertex(xi + 1, zi + 1, min, step, heights);

				// 감김 순서(p00,p11,p10)/(p00,p01,p11)는 평지 근사에서 법선이 +Y를
				// 향하도록 검산한 순서 — 경사가 있어도 뒤집히지 않는다.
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

		// Enemy는 CollisionMask에서 이 레이어를 빼서 지형과 충돌하지 않는다(경사 무시 이동).
		var body = new StaticBody3D { Name = "Floor", CollisionLayer = TerrainCollisionLayer };
		AddChild(body);

		var meshInstance = new MeshInstance3D { Mesh = mesh };
		meshInstance.SetSurfaceOverrideMaterial(0, GrassMaterial);
		body.AddChild(meshInstance);

		// CreateTrimeshShape()가 만드는 ConcavePolygonShape3D는 삼각형 감김 순서로 정해지는
		// 한쪽 면에서만 충돌을 잡는다(특히 Jolt Physics) — BackfaceCollision을 켜서 양면
		// 모두 충돌하게 만들어 winding에 상관없이 항상 막히도록 한다.
		var trimeshShape = mesh.CreateTrimeshShape();
		if (trimeshShape is ConcavePolygonShape3D concaveShape)
			concaveShape.BackfaceCollision = true;
		body.AddChild(new CollisionShape3D { Shape = trimeshShape });
	}

	private static Vector3 CellVertex(int xi, int zi, float min, float step, float[,] heights) =>
		new(min + xi * step, heights[xi, zi], min + zi * step);

	/// <summary>격자로 HeightField.SampleHeight를 훑어 "평지"(BlackAltarMaxSlope 이하
	/// 경사, 절벽/아레나 경계에서 각각 마진 이상 떨어짐) 중 가장 높은 지점을 찾고,
	/// 거기에 BlackAltarScene(기본 res://scenes/black_altar.tscn)을 소환한다.</summary>
	private Vector2 SpawnBlackAltar()
	{
		var scene = BlackAltarScene ?? GD.Load<PackedScene>("res://scenes/black_altar.tscn");
		var (x, z, y) = FindHighestFlatPoint();

		var altar = scene.Instantiate<Node3D>();
		AddChild(altar);
		altar.GlobalPosition = new Vector3((float)x, (float)y, (float)z);
		GD.Print($"[ProceduralArena] 검은색 제단 소환 위치: ({x:F1}, {y:F1}, {z:F1})");
		return new Vector2((float)x, (float)z);
	}

	/// <summary>스탯 제단을 StatAltarCount개까지 배치하고 놓은 자리(XZ)를 반환한다 — 무작위 후보를 뽑아
	/// IsFlatFreeCircle과 간격 규칙을 통과하는 자리만 채택한다(시드가 같으면 같은 배치). 조건이 빡빡해
	/// 개수를 못 채우면 채운 만큼만 두고 경고한다.</summary>
	private List<Vector2> SpawnStatAltars(List<ObstaclePlacement> obstacles, int seed, Vector2 blackAltarXZ)
	{
		var random = new System.Random(seed ^ 0x51A7);
		double bound = ArenaHalfSize - PropBoundaryMargin;
		var placed = new List<Vector2>();

		for (int attempt = 0; attempt < PropPlacementAttempts && placed.Count < StatAltarCount; attempt++)
		{
			double x = (random.NextDouble() * 2.0 - 1.0) * bound;
			double z = (random.NextDouble() * 2.0 - 1.0) * bound;
			var spot = new Vector2((float)x, (float)z);
			if (spot.Length() < StatAltarSpawnClearance || spot.DistanceTo(blackAltarXZ) < StatAltarBlackAltarClearance)
				continue;
			if (IsTooCloseToAny(spot, placed, StatAltarMinSpacing) || !IsFlatFreeCircle(x, z, StatAltarRadius, obstacles))
				continue;

			double y = HeightField.SampleHeight(x, z);
			var altar = new StatAltar { Radius = StatAltarRadius };
			AddChild(altar);
			altar.GlobalPosition = new Vector3((float)x, (float)y, (float)z);
			placed.Add(spot);
			GD.Print($"[ProceduralArena] 스탯 제단 소환 위치: ({x:F1}, {y:F1}, {z:F1})");
		}

		if (placed.Count < StatAltarCount)
			GD.PushWarning($"[ProceduralArena] 스탯 제단 {StatAltarCount}개 중 {placed.Count}개만 배치했습니다 — 배치 조건이 너무 빡빡합니다.");
		return placed;
	}

	/// <summary>보물 상자를 TreasureChestCount개까지 배치한다 — 스탯 제단과 같은 방식이고, 검은색 제단과
	/// 이미 놓인 스탯 제단(altarPositions)에서도 TreasureChestAltarClearance 이상 떨어뜨린다.</summary>
	private List<Vector2> SpawnTreasureChests(List<ObstaclePlacement> obstacles, int seed, Vector2 blackAltarXZ, List<Vector2> altarPositions)
	{
		var random = new System.Random(seed ^ 0x7C35);
		double bound = ArenaHalfSize - PropBoundaryMargin;
		var placed = new List<Vector2>();

		for (int attempt = 0; attempt < PropPlacementAttempts && placed.Count < TreasureChestCount; attempt++)
		{
			double x = (random.NextDouble() * 2.0 - 1.0) * bound;
			double z = (random.NextDouble() * 2.0 - 1.0) * bound;
			var spot = new Vector2((float)x, (float)z);
			if (spot.Length() < TreasureChestSpawnClearance || spot.DistanceTo(blackAltarXZ) < TreasureChestAltarClearance)
				continue;
			if (IsTooCloseToAny(spot, altarPositions, TreasureChestAltarClearance + StatAltarRadius)
				|| IsTooCloseToAny(spot, placed, TreasureChestMinSpacing)
				|| !IsFlatFreeCircle(x, z, TreasureChestRadius, obstacles))
				continue;

			double y = HeightField.SampleHeight(x, z);
			var chest = new TreasureChest();
			AddChild(chest);
			chest.GlobalPosition = new Vector3((float)x, (float)y, (float)z);
			// 상자 정면이 항상 같은 방향이면 단조로우니 시드 기반으로 돌려 놓는다.
			chest.RotationDegrees = new Vector3(0f, (float)(random.NextDouble() * 360.0), 0f);
			placed.Add(spot);
			GD.Print($"[ProceduralArena] 보물 상자 소환 위치: ({x:F1}, {y:F1}, {z:F1})");
		}

		if (placed.Count < TreasureChestCount)
			GD.PushWarning($"[ProceduralArena] 보물 상자 {TreasureChestCount}개 중 {placed.Count}개만 배치했습니다 — 배치 조건이 너무 빡빡합니다.");
		return placed;
	}

	/// <summary>체력 회복의 샘을 HealingSpringCount개까지 배치한다 — 스탯 제단·상자와 같은 방식이고, 검은색
	/// 제단·스탯 제단·상자와 겹치거나 붙지 않게 떨어뜨린다.</summary>
	private List<Vector2> SpawnHealingSprings(List<ObstaclePlacement> obstacles, int seed, Vector2 blackAltarXZ,
		List<Vector2> altarPositions, List<Vector2> chestPositions)
	{
		var random = new System.Random(seed ^ 0x2B6D);
		double bound = ArenaHalfSize - PropBoundaryMargin;
		var placed = new List<Vector2>();

		for (int attempt = 0; attempt < PropPlacementAttempts && placed.Count < HealingSpringCount; attempt++)
		{
			double x = (random.NextDouble() * 2.0 - 1.0) * bound;
			double z = (random.NextDouble() * 2.0 - 1.0) * bound;
			var spot = new Vector2((float)x, (float)z);
			if (spot.Length() < HealingSpringSpawnClearance
				|| spot.DistanceTo(blackAltarXZ) < HealingSpringRadius + HealingSpringClearance)
				continue;
			if (IsTooCloseToAny(spot, altarPositions, HealingSpringRadius + StatAltarRadius + HealingSpringClearance)
				|| IsTooCloseToAny(spot, chestPositions, HealingSpringRadius + TreasureChestRadius + HealingSpringClearance)
				|| IsTooCloseToAny(spot, placed, HealingSpringMinSpacing)
				|| !IsFlatFreeCircle(x, z, HealingSpringRadius, obstacles))
				continue;

			double y = HeightField.SampleHeight(x, z);
			var spring = new HealingSpring { Radius = HealingSpringRadius };
			AddChild(spring);
			spring.GlobalPosition = new Vector3((float)x, (float)y, (float)z);
			placed.Add(spot);
			GD.Print($"[ProceduralArena] 회복의 샘 소환 위치: ({x:F1}, {y:F1}, {z:F1})");
		}

		if (placed.Count < HealingSpringCount)
			GD.PushWarning($"[ProceduralArena] 회복의 샘 {HealingSpringCount}개 중 {placed.Count}개만 배치했습니다 — 배치 조건이 너무 빡빡합니다.");
		return placed;
	}

	/// <summary>독가시 덤불을 PoisonBushCount개까지 배치한다 — 다른 오브젝트와 겹치지 않게 떨어뜨리고, 플레이어
	/// 시작 지점 근처에는 두지 않는다.</summary>
	private void SpawnPoisonBushes(List<ObstaclePlacement> obstacles, int seed, Vector2 blackAltarXZ,
		List<Vector2> altarPositions, List<Vector2> chestPositions, List<Vector2> springPositions)
	{
		var random = new System.Random(seed ^ 0x61F3);
		double bound = ArenaHalfSize - PropBoundaryMargin;
		var placed = new List<Vector2>();

		for (int attempt = 0; attempt < PropPlacementAttempts && placed.Count < PoisonBushCount; attempt++)
		{
			double x = (random.NextDouble() * 2.0 - 1.0) * bound;
			double z = (random.NextDouble() * 2.0 - 1.0) * bound;
			var spot = new Vector2((float)x, (float)z);
			if (spot.Length() < PoisonBushSpawnClearance
				|| spot.DistanceTo(blackAltarXZ) < PoisonBushRadius + PoisonBushClearance + 2f)
				continue;
			if (IsTooCloseToAny(spot, altarPositions, PoisonBushRadius + StatAltarRadius + PoisonBushClearance)
				|| IsTooCloseToAny(spot, chestPositions, PoisonBushRadius + TreasureChestRadius + PoisonBushClearance)
				|| IsTooCloseToAny(spot, springPositions, PoisonBushRadius + HealingSpringRadius + PoisonBushClearance)
				|| IsTooCloseToAny(spot, placed, PoisonBushMinSpacing)
				|| !IsFlatFreeCircle(x, z, PoisonBushRadius, obstacles))
				continue;

			double y = HeightField.SampleHeight(x, z);
			var bush = new PoisonThornBush { Radius = PoisonBushRadius };
			AddChild(bush);
			bush.GlobalPosition = new Vector3((float)x, (float)y, (float)z);
			placed.Add(spot);
		}

		if (placed.Count < PoisonBushCount)
			GD.PushWarning($"[ProceduralArena] 독가시 덤불 {PoisonBushCount}개 중 {placed.Count}개만 배치했습니다 — 배치 조건이 너무 빡빡합니다.");
	}

	private static bool IsTooCloseToAny(Vector2 spot, List<Vector2> others, float minDistance)
	{
		foreach (var other in others)
			if (spot.DistanceTo(other) < minDistance)
				return true;
		return false;
	}

	/// <summary>(x, z)를 중심으로 한 반지름 radius의 원이 소품을 놓을 수 있는 자리인지 — 절벽에서 떨어져
	/// 있고, 중심과 원 둘레 PropRingSamples곳이 모두 PropMaxSlope 이하의 평지이며 높이가 중심과
	/// PropMaxHeightVariation 이내(한 층)이고, 나무와 겹치지 않아야 한다.</summary>
	private bool IsFlatFreeCircle(double x, double z, double radius, List<ObstaclePlacement> obstacles)
	{
		if (HeightField.IsNearCliffEdge(x, z, radius + 1.5))
			return false;

		double centerHeight = HeightField.SampleHeight(x, z);
		for (int i = -1; i < PropRingSamples; i++)
		{
			double sx = x, sz = z;
			if (i >= 0)
			{
				double angle = Mathf.Tau * i / PropRingSamples;
				sx += System.Math.Cos(angle) * radius;
				sz += System.Math.Sin(angle) * radius;
			}
			if (HeightField.SlopeAt(sx, sz) > PropMaxSlope)
				return false;
			if (System.Math.Abs(HeightField.SampleHeight(sx, sz) - centerHeight) > PropMaxHeightVariation)
				return false;
		}

		foreach (var tree in obstacles)
		{
			double dx = tree.X - x, dz = tree.Z - z;
			double minDistance = radius + tree.Radius + PropTreeMargin;
			if (dx * dx + dz * dz < minDistance * minDistance)
				return false;
		}

		return true;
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

	/// <summary>정점 색 가중 평균에서 이 색이 얼마나 우세하게 반영될지 — 잔디는 흔한
	/// 기본값이라 낮게, 흙길/절벽은 드물지만 중요해서 높게 잡는다.</summary>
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

	/// <summary>나무 "그림" 자체를 콜리전(CylinderShape3D)과 별개로 더 크게 그리는
	/// 시각 전용 배율 — 밑동이 지면에 붙어있도록 그만큼 위로 올려 그린다(BuildObstacles
	/// 참고).</summary>
	private const float TreeVisualScale = 2f;

	/// <summary>장애물은 나무 빌보드 스프라이트로 그리고, 충돌은 보이지 않는
	/// CylinderShape3D로 별도 유지한다(시각과 충돌 분리, 스폰 검증/회피 판정은 반경
	/// 기준 그대로). 스프라이트 세로 크기(PixelSize)는 원통 높이(radius*2.2)에
	/// TreeVisualScale을 곱해 정하고, 밑동이 지면에서 뜨지 않도록 그만큼 위로 옮겨
	/// 붙인다.</summary>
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
