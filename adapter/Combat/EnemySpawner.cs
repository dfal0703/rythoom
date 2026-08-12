using Godot;
using Rythoom.Adapter.Resources;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 오픈 아레나에서 적을 주기적으로 스폰해 플레이어를 향해 다가오게 한다. 예전엔 고정
/// 코어(ProtectTarget)를 지키는 디펜스 스포너였지만(폐기됨), 핵앤슬래시 전환으로
/// 목표가 "플레이어 본인"이 됐기 때문에 스폰 위치도 플레이어를 중심으로 한 고리
/// 구간에서 매번 다시 계산한다 — 플레이어가 맵을 돌아다녀도 항상 시야 밖 적당한
/// 거리에서 적이 나타나게 하기 위해서다.
///
/// ProceduralArena._Ready()가 장애물 배치를 끝낸 뒤 Initialize(pathGrid)를 호출해줘야
/// 스폰이 시작된다 — 그 전에는 걸을 수 있는 영역 정보가 없어 스폰 위치를 검증할 수
/// 없기 때문.
/// </summary>
public partial class EnemySpawner : Node3D
{
    [Export] public PackedScene? EnemyScene;
    [Export] public EnemyResource? EnemyDefinition;
    [Export] public double SpawnIntervalSeconds = 3.0;
    [Export] public float SpawnRadiusMin = 14f;
    [Export] public float SpawnRadiusMax = 22f;

    private const int MaxSpawnPositionAttempts = 8;

    private PackedScene _enemyScene = null!;
    private Node3D _player = null!;
    private ArenaPathGrid? _pathGrid;
    private double _timer;

    /// <summary>ProceduralArena가 장애물 배치를 마친 뒤 호출 — 이게 불릴 때까지 스폰은 대기한다.</summary>
    public void Initialize(ArenaPathGrid pathGrid)
    {
        _pathGrid = pathGrid;
    }

    public override void _Ready()
    {
        _enemyScene = EnemyScene ?? GD.Load<PackedScene>("res://scenes/enemy.tscn");
        _player = GetTree().GetFirstNodeInGroup("player") as Node3D
            ?? throw new System.InvalidOperationException("[EnemySpawner] \"player\" 그룹 노드를 찾을 수 없음");
        _timer = SpawnIntervalSeconds;
    }

    public override void _Process(double delta)
    {
        if (_pathGrid is null)
            return;

        _timer -= delta;
        if (_timer > 0)
            return;

        _timer = SpawnIntervalSeconds;
        SpawnEnemy();
    }

    private void SpawnEnemy()
    {
        Vector3? spawnPosition = RandomSpawnPositionAroundPlayer();
        if (spawnPosition is null)
        {
            GD.Print("[EnemySpawner] 적당한 스폰 위치를 못 찾음 — 스폰 취소");
            return;
        }

        var enemy = _enemyScene.Instantiate<Enemy>();
        var definition = (EnemyDefinition ?? GD.Load<EnemyResource>("res://resources/enemies/basic.tres")).ToCore();
        enemy.Configure(definition, _pathGrid!, _player);
        // GlobalPosition은 트리에 들어간 뒤에 설정 — Projectile/FireTornado와 동일한 이유.
        GetTree().CurrentScene.AddChild(enemy);
        enemy.GlobalPosition = spawnPosition.Value;
    }

    private Vector3? RandomSpawnPositionAroundPlayer()
    {
        for (int attempt = 0; attempt < MaxSpawnPositionAttempts; attempt++)
        {
            float angle = (float)GD.RandRange(0.0, Mathf.Tau);
            float radius = (float)GD.RandRange(SpawnRadiusMin, SpawnRadiusMax);
            Vector3 playerPos = _player.GlobalPosition;
            var candidate = new Vector3(
                playerPos.X + radius * Mathf.Cos(angle),
                0.9f,
                playerPos.Z + radius * Mathf.Sin(angle));

            if (_pathGrid!.IsWalkable(candidate))
                return candidate;
        }
        return null;
    }
}
