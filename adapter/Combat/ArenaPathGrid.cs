using System.Collections.Generic;
using Godot;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// ProceduralMapGenerator가 만든 장애물 배치를 1m 격자로 샘플링해 "장애물 안쪽인지"만
/// 표시하는 그리드 — EnemySpawner가 스폰 지점이 장애물 안쪽에 박히지 않았는지 검증하는
/// 용도로 쓰인다. 경사는 신경 쓰지 않는다(지형 위 이동은 물리 레이어 분리로 처리,
/// Floor는 CollisionLayer 2라 Enemy와 충돌하지 않음).
///
/// 격자 범위 밖(아레나 바깥)은 항상 안전하지 않음(false)으로 처리한다. 경계 벽
/// (ProceduralArena.BuildBoundaryWalls, 두께 1m가 ±ArenaHalfSize에 걸쳐 있음) 안쪽으로도
/// BoundaryMargin만큼 걷어내서, 스폰된 몬스터가 벽 콜리전 박스에 겹쳐 끼이지 않게 한다.
/// </summary>
public sealed class ArenaPathGrid
{
    private const float CellSize = 1f;
    /// <summary>장애물 반경에 더하는 여유 — 캐릭터 충돌 반경만큼 벽에 끼지 않도록.</summary>
    private const float ObstacleMargin = 0.5f;
    /// <summary>아레나 경계 벽(두께 1m, ±ArenaHalfSize 중심)으로부터 걷어내는 여유 —
    /// 벽 콜리전 박스(안쪽 면이 ArenaHalfSize - 0.5)에 캐릭터가 겹쳐 스폰되지 않도록
    /// 충분히 안쪽까지 걷어낸다.</summary>
    private const float BoundaryMargin = 2f;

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
        float innerBound = arenaHalfSize - BoundaryMargin;

        for (int gx = 0; gx < width; gx++)
        {
            for (int gz = 0; gz < height; gz++)
            {
                float worldX = min + gx * CellSize;
                float worldZ = min + gz * CellSize;
                bool withinBoundary = Mathf.Abs(worldX) <= innerBound && Mathf.Abs(worldZ) <= innerBound;
                walkable[gx, gz] = withinBoundary && !IsInsideAnyObstacle(worldX, worldZ, obstacles);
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

    /// <summary>격자 범위 밖(아레나 바깥)은 항상 false.</summary>
    public bool IsWalkable(Vector3 world)
    {
        var grid = WorldToGrid(world);
        if (grid is not { } cell)
            return false;
        return _walkable[cell.X, cell.Y];
    }

    private (int X, int Y)? WorldToGrid(Vector3 world)
    {
        int gx = Mathf.RoundToInt((world.X - _origin.X) / CellSize);
        int gz = Mathf.RoundToInt((world.Z - _origin.Z) / CellSize);
        if (gx < 0 || gx >= _width || gz < 0 || gz >= _height)
            return null;
        return (gx, gz);
    }
}
