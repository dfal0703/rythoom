using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Resources;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 오픈 아레나에서 적을 주기적으로 스폰해 플레이어를 향해 다가오게 한다. 예전엔 고정
/// 코어(ProtectTarget)를 지키는 디펜스 스포너였지만(폐기됨), 핵앤슬래시 전환으로
/// 목표가 "플레이어 본인"이 됐기 때문에 스폰 위치도 플레이어를 중심으로 한 고리
/// 구간에서 매번 다시 계산한다 — 플레이어가 맵을 돌아다녀도 항상 시야 밖 적당한
/// 거리에서 적이 나타나게 하기 위해서다. 지형에 고저차가 생긴 뒤로는 스폰 높이도
/// 고정값이 아니라 그 지점의 지면 높이(TerrainHeightField)를 샘플링해서 정한다 —
/// 안 그러면 언덕 위/아래에서 땅에 파묻히거나 공중에 뜬 채로 스폰된다.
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
    /// Enemy.GroundOffset과 같은 값으로 유지할 것(2026-08-14 재수정: 캡슐→박스
    /// 콜라이더 교체로 0.9 → 0.5).</summary>
    [Export] public float SpawnGroundOffset = 0.5f;

    /// <summary>false면 GameManager.LegionTimerElapsed가 발신될 때까지 스폰을 쉰다
    /// (2026-08-18 사용자 요청: "재앙의 군단 소환까지 - 03:00에서 타이머가 줄어드는거지.
    /// 타이머가 끝나면, 기존 몬스터에 더해서, 재앙의 군단 몬스터가 스폰돼") — 기존
    /// 스폰(EnemySpawner)은 true 그대로 두고, "재앙의 군단" 전용 스폰 노드만 이걸
    /// false로 둬서 3분 뒤에 합류하도록 한다(battlemap1.tscn "LegionEnemySpawner").</summary>
    [Export] public bool StartActive = true;

    /// <summary>살아있는 "monster" 그룹 전체 개수가 이 값 이상이면 스폰을 건너뛴다
    /// (2026-08-18 사용자 요청: "재앙의 군단 소환되고 시간 조금 지나면 몹 엄청
    /// 많아져서 렉 심해지거든? 개선방안 생각해줘") — 예전엔 두 스포너(기존 3초
    /// 간격 + 재앙의 군단용 1.2초 간격) 다 상한 없이 무한정 스폰을 계속해서, 판이
    /// 오래 지속될수록 몬스터 수가 끝없이 누적되며 몬스터 수에 비례해 스케일하는
    /// 여러 로직(오르기 레이캐스트, AI 등)이 같이 느려졌다. "monster" 그룹은 어느
    /// 스포너가 낳았든 전부 공유하므로(Enemy._Ready의 AddToGroup), 두 스포너가 이
    /// 상한 하나를 같이 지킨다 — 상한에 걸리면 그냥 이번 타이밍만 건너뛰고, 다음
    /// 스폰 시도 때 다시 확인한다(몬스터가 죽어서 여유가 생기면 자동으로 재개).
    /// 스폰 위치/빈도/판정 등 기존 동작 자체는 상한 아래에서 전혀 안 바뀐다.
    /// 2026-08-18 재수정: "최대 몬스터 100으로 늘리되, 이건 원시적인 해결 방법이니
    /// 근본적 원인을 감소시킬 방법도 찾아봐" — 60→100으로 올리고, 렉의 실제 원인
    /// 중 하나로 확인된 "재앙의 군단" 전용 오라(반투명 구체, 양면 렌더링)의 렌더링
    /// 비용을 Enemy.SetupAura에서 별도로 낮췄다(scenes/enemy.tscn 참고) — 몬스터
    /// 수 자체를 줄이는 이 상한과는 별개의 원인이라 각각 손봄.</summary>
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
        var definition = (EnemyResourceOverride ?? GD.Load<EnemyResource>("res://resources/enemies/basic.tres")).ToCore();
        enemy.Configure(definition, _heightField!, _player);
        // GlobalPosition은 트리에 들어간 뒤에 설정 — Projectile과 동일한 이유.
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
