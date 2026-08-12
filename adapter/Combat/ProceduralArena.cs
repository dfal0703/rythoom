using Godot;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 핵앤슬래시 오픈 아레나 — 절차적으로 흩뿌린 장애물을 씬 시작 시 런타임에 생성한다.
/// 기존 battlemap1의 손으로 배치한 디펜스용 벽/코어 구조(폐기됨)를 대체: 맵마다 씬을
/// 새로 그릴 필요 없이 시드만 바뀌면 매 판 다른 배치가 나온다.
///
/// 크기는 기존 battlemap1 플레이 가능 영역(약 52x52) 대비 한 변 기준 4배(제안서
/// 반영 예정)로 잡아 기본값을 200x200(ArenaHalfSize=100)로 둠 — 정확한 배율은
/// 기획 확정 전까지 이 Export 값으로 조정 가능하게 열어둔다.
/// </summary>
public partial class ProceduralArena : Node3D
{
    [Export] public float ArenaHalfSize = 100f;
    [Export] public float SafeZoneRadius = 10f;
    [Export] public float MinObstacleSpacing = 6f;
    [Export] public float ObstacleRadius = 1.2f;
    [Export] public int ObstacleCount = 160;
    /// <summary>-1이면 매 판 다른 랜덤 시드를 사용. 재현 가능한 테스트가 필요하면 고정값 지정.</summary>
    [Export] public int Seed = -1;
    [Export] public NodePath EnemySpawnerPath = "EnemySpawner";

    private static readonly StandardMaterial3D GrassMaterial = new()
    {
        AlbedoColor = new Color(0.29f, 0.5f, 0.22f),
        Roughness = 1.0f,
    };

    private static readonly StandardMaterial3D ObstacleMaterial = new()
    {
        AlbedoColor = new Color(0.42f, 0.4f, 0.38f),
        Roughness = 0.9f,
    };

    public ArenaPathGrid PathGrid { get; private set; } = null!;

    public override void _Ready()
    {
        int seed = Seed >= 0 ? Seed : (int)GD.Randi();
        var generator = new ProceduralMapGenerator(ArenaHalfSize, SafeZoneRadius, MinObstacleSpacing, ObstacleRadius);
        var obstacles = generator.Generate(seed, ObstacleCount);

        BuildFloor();
        BuildBoundaryWalls();
        BuildObstacles(obstacles);

        PathGrid = ArenaPathGrid.Build(ArenaHalfSize, obstacles);

        if (HasNode(EnemySpawnerPath) && GetNode(EnemySpawnerPath) is EnemySpawner spawner)
            spawner.Initialize(PathGrid);
        else
            GD.PushWarning("[ProceduralArena] EnemySpawner를 못 찾음 — 장애물 경로 정보를 못 넘겼습니다.");
    }

    private void BuildFloor()
    {
        float size = ArenaHalfSize * 2f;
        var body = new StaticBody3D { Name = "Floor" };
        AddChild(body);

        var mesh = new PlaneMesh { Size = new Vector2(size, size) };
        var meshInstance = new MeshInstance3D { Mesh = mesh };
        meshInstance.SetSurfaceOverrideMaterial(0, GrassMaterial);
        body.AddChild(meshInstance);

        var shape = new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(size, 0.1f, size) } };
        shape.Position = new Vector3(0, -0.05f, 0);
        body.AddChild(shape);
    }

    private void BuildBoundaryWalls()
    {
        const float wallHeight = 4f;
        const float wallThickness = 1f;
        float half = ArenaHalfSize;
        float size = half * 2f;

        AddBoundaryWall("WallNorth", new Vector3(0, wallHeight / 2f, -half), new Vector3(size, wallHeight, wallThickness));
        AddBoundaryWall("WallSouth", new Vector3(0, wallHeight / 2f, half), new Vector3(size, wallHeight, wallThickness));
        AddBoundaryWall("WallWest", new Vector3(-half, wallHeight / 2f, 0), new Vector3(wallThickness, wallHeight, size));
        AddBoundaryWall("WallEast", new Vector3(half, wallHeight / 2f, 0), new Vector3(wallThickness, wallHeight, size));
    }

    private void AddBoundaryWall(string name, Vector3 position, Vector3 size)
    {
        var body = new StaticBody3D { Name = name, Position = position };
        AddChild(body);
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
    }

    private void BuildObstacles(System.Collections.Generic.List<ObstaclePlacement> obstacles)
    {
        var container = new Node3D { Name = "Obstacles" };
        AddChild(container);

        foreach (var o in obstacles)
        {
            float radius = (float)o.Radius;
            float height = radius * 2.2f;
            var body = new StaticBody3D
            {
                Name = "Obstacle",
                Position = new Vector3((float)o.X, height / 2f, (float)o.Z),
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
