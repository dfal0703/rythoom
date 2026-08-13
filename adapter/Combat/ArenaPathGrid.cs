using System.Collections.Generic;
using Godot;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// ProceduralMapGenerator가 만든 장애물 배치를 1m 격자로 샘플링해 "장애물 안쪽인지"만
/// 표시하는 그리드. 예전엔 Core.Pathfinding.GridAStar에 넘겨 적 길찾기에도 썼지만,
/// 핵앤슬래시 전환 후 적이 경사를 신경 쓰지 않고 플레이어를 향해 직선으로 걸어가는
/// 방식(Enemy._PhysicsProcess)으로 바뀌면서 A*는 제거됨 — 이제 이 그리드는
/// EnemySpawner가 스폰 지점이 장애물 안쪽에 박히지 않았는지 검증하는 용도로만 쓰인다.
/// 경사는 더 이상 이 그리드가 신경 쓰지 않는다 — 지형 위 이동은 물리 레이어 분리로
/// 처리한다(Floor를 CollisionLayer 2로 옮겨 Enemy가 지형과 충돌하지 않게 함).
/// </summary>
public sealed class ArenaPathGrid
{
    private const float CellSize = 1f;
    /// <summary>장애물 반경에 더하는 여유 — 캐릭터 충돌 반경만큼 벽에 끼지 않도록.</summary>
    private const float ObstacleMargin = 0.5f;

    private readonly Vector3 _origin;
    private readonly int _width;
    private readonly int _height;
    private readonly bool[,] _walkable;

    private ArenaPathGrid(Vector3 origin, int width, int height, bool[,] walkable)
    {
        _origin = origin;
        _width = width;
        _height = height;
        _walkable = walkable;
    }

    public static ArenaPathGrid Build(float arenaHalfSize, IReadOnlyList<ObstaclePlacement> obstacles)
    {
        float min = -arenaHalfSize, max = arenaHalfSize;
        int width = Mathf.CeilToInt((max - min) / CellSize) + 1;
        int height = Mathf.CeilToInt((max - min) / CellSize) + 1;
        var walkable = new bool[width, height];

        for (int gx = 0; gx < width; gx++)
        {
            for (int gz = 0; gz < height; gz++)
            {
                float worldX = min + gx * CellSize;
                float worldZ = min + gz * CellSize;
                walkable[gx, gz] = !IsInsideAnyObstacle(worldX, worldZ, obstacles);
            }
        }

        return new ArenaPathGrid(new Vector3(min, 0f, min), width, height, walkable);
    }

    private static bool IsInsideAnyObstacle(float x, float z, IReadOnlyList<ObstaclePlacement> obstacles)
    {
        foreach (var o in obstacles)
        {
            float dx = (float)o.X - x, dz = (float)o.Z - z;
            float r = (float)o.Radius + ObstacleMargin;
            if (dx * dx + dz * dz < r * r)
                return true;
        }
        return false;
    }

    public bool IsWalkable(Vector3 world)
    {
        var (gx, gy) = WorldToGrid(world);
        return _walkable[gx, gy];
    }

    private (int X, int Y) WorldToGrid(Vector3 world) => (
        Mathf.Clamp(Mathf.RoundToInt((world.X - _origin.X) / CellSize), 0, _width - 1),
        Mathf.Clamp(Mathf.RoundToInt((world.Z - _origin.Z) / CellSize), 0, _height - 1)
    );
}
