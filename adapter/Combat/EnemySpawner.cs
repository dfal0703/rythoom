using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Resources;
using Rythoom.Core.Combat;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 오픈 아레나에서 적을 주기적으로 스폰해 플레이어를 향해 다가오게 한다. 스폰
/// 위치는 플레이어를 중심으로 한 고리 구간에서 매번 다시 계산해, 플레이어가 맵을
/// 돌아다녀도 항상 시야 밖 적당한 거리에서 적이 나타나게 한다. 스폰 높이는 고정값이
/// 아니라 그 지점의 지면 높이(TerrainHeightField)를 샘플링해서 정한다 — 안 그러면
/// 언덕 위/아래에서 땅에 파묻히거나 공중에 뜬 채로 스폰된다.
///
/// ProceduralArena._Ready()가 장애물/지형 배치를 끝낸 뒤 Initialize(pathGrid, heightField)를
/// 호출해줘야 스폰이 시작된다 — 그 전에는 걸을 수 있는 영역/지형 정보가 없어 스폰
/// 위치를 검증할 수 없기 때문.
/// </summary>
public partial class EnemySpawner : Node3D
{
    [Export] public PackedScene? EnemyScene;
    /// <summary>지정하지 않으면 resources/enemies/basic.tres를 기본값으로 쓴다. 이름이
    /// Core.Combat.EnemyDefinition(레코드 타입)과 겹치지 않도록 Override를 붙였다.</summary>
    [Export] public EnemyResource? EnemyResourceOverride;
    [Export] public double SpawnIntervalSeconds = 3.0;
    [Export] public float SpawnRadiusMin = 14f;
    [Export] public float SpawnRadiusMax = 22f;
    /// <summary>스폰 지점 지면 위로 띄우는 높이 — 캐릭터가 지형에 파묻히지 않도록.
    /// Enemy.GroundOffset과 같은 값으로 유지할 것.</summary>
    [Export] public float SpawnGroundOffset = 0.5f;

    /// <summary>false면 GameManager.LegionTimerElapsed가 발신될 때까지 스폰을 쉰다.
    /// 기존 스폰(EnemySpawner)은 true로 두고, "재앙의 군단" 전용 스폰 노드
    /// (battlemap1.tscn "LegionEnemySpawner")만 false로 둬서 타이머 종료 후 합류하도록
    /// 한다.</summary>
    [Export] public bool StartActive = true;

    /// <summary>true면 새로 낳는 몬스터가 재앙의 군단 강화 단계(GameManager.LegionStrengthStep)만큼
    /// 강해진다 — "재앙의 군단" 전용 스폰 노드만 켠다.</summary>
    [Export] public bool GrowsStronger = false;

    /// <summary>지정하면 몬스터를 낳을 때마다 RareSpawnChance의 확률로 이 몬스터(황금 몬스터)를 대신 낳는다 —
    /// 이미 살아 있는 황금 몬스터가 있으면 낳지 않는다.</summary>
    [Export] public EnemyResource? RareEnemyResource;
    [Export] public double RareSpawnChance = GoldenMonster.SpawnChance;

    /// <summary>살아있는 "monster" 그룹 전체 개수가 이 값 이상이면 스폰을 건너뛴다 —
    /// 몬스터 수에 비례해 느려지는 로직(오르기 레이캐스트, AI 등)의 성능을 지키기
    /// 위한 상한이다. "monster" 그룹은 어느 스포너가 낳았든 공유하므로(Enemy._Ready의
    /// AddToGroup), 여러 스포너가 이 상한 하나를 같이 지킨다 — 상한에 걸리면 이번
    /// 타이밍만 건너뛰고 다음 스폰 시도 때 다시 확인한다(몬스터가 죽어 여유가 생기면
    /// 자동 재개). 스폰 위치/빈도/판정 등 상한 아래의 동작 자체는 바뀌지 않는다.</summary>
    [Export] public int MaxActiveMonsters = 100;

    private const int MaxSpawnPositionAttempts = 8;

    private PackedScene _enemyScene = null!;
    private Node3D _player = null!;
    private ArenaPathGrid? _pathGrid;
    private TerrainHeightField? _heightField;
    private GameManager _gameManager = null!;
    private double _timer;
    private bool _active;

    /// <summary>ProceduralArena가 장애물/지형 배치를 마친 뒤 호출 — 이게 불릴 때까지 스폰은 대기한다.</summary>
    public void Initialize(ArenaPathGrid pathGrid, TerrainHeightField heightField)
    {
        _pathGrid = pathGrid;
        _heightField = heightField;
    }

    public override void _Ready()
    {
        _enemyScene = EnemyScene ?? GD.Load<PackedScene>("res://scenes/enemy.tscn");
        _player = GetTree().GetFirstNodeInGroup("player") as Node3D
            ?? throw new System.InvalidOperationException("[EnemySpawner] \"player\" 그룹 노드를 찾을 수 없음");
        _timer = SpawnIntervalSeconds;
        _active = StartActive;

        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.LegionTimerElapsed += OnLegionTimerElapsed;
    }

    public override void _ExitTree()
    {
        _gameManager.LegionTimerElapsed -= OnLegionTimerElapsed;
    }

    private void OnLegionTimerElapsed()
    {
        if (_active)
            return; // 이미 처음부터 활성 상태였던 스포너(기존 몬스터)는 이 전환과 무관.

        _active = true;
        GD.Print("[EnemySpawner] 재앙의 군단 활성화!");
    }

    public override void _Process(double delta)
    {
        if (!_active || _pathGrid is null || _heightField is null)
            return;

        _timer -= delta;
        if (_timer > 0)
            return;

        _timer = SpawnIntervalSeconds;

        if (GetTree().GetNodesInGroup("monster").Count >= MaxActiveMonsters)
            return; // 상한 도달 — 이번 타이밍은 건너뛰고 다음 간격에 다시 확인.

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
        bool rare = RareEnemyResource is not null && GD.Randf() < RareSpawnChance
            && GetTree().GetFirstNodeInGroup(Enemy.GoldenGroup) is null;
        var definition = (rare ? RareEnemyResource! : EnemyResourceOverride ?? GD.Load<EnemyResource>("res://resources/enemies/basic.tres")).ToCore();
        if (GrowsStronger && !rare)
            definition = LegionScaling.Scale(definition, _gameManager.LegionStrengthStep);
        enemy.Configure(definition, _heightField!, _player);
        // 트리에 넣기 전에 위치를 정한다(씬 루트가 항등 변환이라 로컬 = 월드). 넣은 뒤에 옮기면 몬스터가
        // 물리 공간에 월드 원점에서 먼저 생겨, 그때 원점 근처에 서 있던 플레이어를 몬스터 위로 밀어 올리고
        // 몬스터가 옮겨질 때 발판처럼 같이 실려 간다.
        enemy.Position = spawnPosition.Value;
        GetTree().CurrentScene.AddChild(enemy);
        if (rare)
            GetNode<NoticeCenter>("/root/NoticeCenter").Push(
                $"{definition.DisplayName}가 나타났습니다! 잡으면 경험치를 많이 줍니다.", NoticeCenter.QuestCompleteColor);
    }

    private Vector3? RandomSpawnPositionAroundPlayer()
    {
        for (int attempt = 0; attempt < MaxSpawnPositionAttempts; attempt++)
        {
            float angle = (float)GD.RandRange(0.0, Mathf.Tau);
            float radius = (float)GD.RandRange(SpawnRadiusMin, SpawnRadiusMax);
            Vector3 playerPos = _player.GlobalPosition;
            float x = playerPos.X + radius * Mathf.Cos(angle);
            float z = playerPos.Z + radius * Mathf.Sin(angle);
            float groundY = (float)_heightField!.SampleHeight(x, z);
            var candidate = new Vector3(x, groundY + SpawnGroundOffset, z);

            if (_pathGrid!.IsWalkable(candidate))
                return candidate;
        }
        return null;
    }
}
