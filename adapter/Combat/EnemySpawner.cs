using Godot;
using Rythoom.Adapter.Resources;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// battlemap1의 Fan(부채꼴 벌판)에서 적을 주기적으로 스폰해 코어(ProtectTarget)로
/// 걸어가게 한다. 스폰 위치는 Fan의 둥근 바깥 테두리(반지름 30, Walls의 FanWall
/// 세그먼트들이 막고 있는 경계)보다 안쪽으로 물러난 고리 구간에서 무작위로 뽑는다
/// — "코어와 먼 부분"인 바깥 곡선에 바짝 붙어 벽에 끼는 걸 피하기 위해서다. 이
/// 중심/반지름/각도 값은 BattleMapPathGrid의 Fan 다각형과 같은 근거(벽을 세울 때
/// 검증한 world 좌표)에서 나온 값이라 여기서만 따로 바뀔 일은 없다.
/// </summary>
public partial class EnemySpawner : Node3D
{
    [Export] public PackedScene? EnemyScene;
    [Export] public EnemyResource? EnemyDefinition;
    [Export] public NodePath CorePath = "../ProtectTarget";
    [Export] public double SpawnIntervalSeconds = 3.0;

    private static readonly Vector2 FanCenter = new(0f, -10f);
    private const float SpawnRadiusMin = 12f;
    private const float SpawnRadiusMax = 26f;
    private static readonly float SpawnAngleMinRad = Mathf.DegToRad(-136.4f);
    private static readonly float SpawnAngleMaxRad = Mathf.DegToRad(-43.6f);
    private const float SpawnHeight = 0.9f;

    private PackedScene _enemyScene = null!;
    private Node3D _core = null!;
    private BattleMapPathGrid _pathGrid = null!;
    private double _timer;

    public override void _Ready()
    {
        _enemyScene = EnemyScene ?? GD.Load<PackedScene>("res://scenes/enemy.tscn");
        _core = GetNode<Node3D>(CorePath);
        _pathGrid = BattleMapPathGrid.BuildBattleMap1();
        _timer = SpawnIntervalSeconds;
    }

    public override void _Process(double delta)
    {
        _timer -= delta;
        if (_timer > 0)
            return;

        _timer = SpawnIntervalSeconds;
        SpawnEnemy();
    }

    private void SpawnEnemy()
    {
        Vector3 spawnPosition = RandomSpawnPosition();
        var waypoints = _pathGrid.FindWorldPath(spawnPosition, _core.GlobalPosition);
        if (waypoints is null)
        {
            GD.Print("[EnemySpawner] 코어까지 가는 경로를 못 찾음 — 스폰 취소");
            return;
        }
        waypoints.Add(_core.GlobalPosition);

        var enemy = _enemyScene.Instantiate<Enemy>();
        var definition = (EnemyDefinition ?? GD.Load<EnemyResource>("res://resources/enemies/basic.tres")).ToCore();
        enemy.Configure(definition, waypoints);
        // GlobalPosition은 트리에 들어간 뒤에 설정 — Projectile/FireTornado와 동일한 이유.
        GetTree().CurrentScene.AddChild(enemy);
        enemy.GlobalPosition = spawnPosition;
    }

    private static Vector3 RandomSpawnPosition()
    {
        float angle = (float)GD.RandRange(SpawnAngleMinRad, SpawnAngleMaxRad);
        float radius = (float)GD.RandRange(SpawnRadiusMin, SpawnRadiusMax);
        float x = FanCenter.X + radius * Mathf.Cos(angle);
        float z = FanCenter.Y + radius * Mathf.Sin(angle);
        return new Vector3(x, SpawnHeight, z);
    }
}
