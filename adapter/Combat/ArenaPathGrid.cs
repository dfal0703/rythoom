using System.Collections.Generic;
using Godot;
using Rythoom.Core.MapGen;
using Rythoom.Core.Pathfinding;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// ProceduralMapGenerator가 만든 장애물 배치 + TerrainHeightField의 경사를 1m 격자로
/// 샘플링해서 Core.Pathfinding.GridAStar에 넘기는 어댑터. 기존 BattleMapPathGrid(디펜스용
/// battlemap1에 손으로 그린 Floor/Corridor/Fan 좌표를 하드코딩했던 클래스, 폐기됨)를
/// 대체 — 이제 맵 형태가 씬마다 고정이 아니라 장애물/지형 함수에서 나오므로, 맵이
/// 늘어나도 이 클래스 하나만 재사용하면 된다. 경사가 MaxWalkableSlope보다 가파른
/// 칸은 절벽으로 취급해 걸을 수 없음으로 표시한다 — 언덕은 오를 수 있어도 절벽은
/// 못 오르게 하기 위해서(megabonk류 고저차 지형에서 자연스러운 장애물 역할).
/// </summary>
public sealed class ArenaPathGrid
{
    private const float CellSize = 1f;
    /// <summary>장애물 반경에 더하는 여유 — 캐릭터 충돌 반경만큼 벽에 끼지 않도록.</summary>
    private const float ObstacleMargin = 0.5f;
    /// <summary>경사 판정용으로 이웃 칸까지 재는 보조 거리(격자 칸 크기와 별개).</summary>
    private const float SlopeSampleDistance = 1f;

    private readonly Vector3 _origin;
    private readonly int _width;
    private readonly int _height;
    private readonly bool[,] _walkable;
    private readonly GridAStar _astar;

    private ArenaPathGrid(Vector3 origin, int width, int height, bool[,] walkable)
    {
        _origin = origin;
        _width = width;
        _height = height;
        _walkable = walkable;
        _astar = new GridAStar(walkable);
    }

    public static ArenaPathGrid Build(float arenaHalfSize, IReadOnlyList<ObstaclePlacement> obstacles,
        TerrainHeightField heightField, double maxWalkableSlope)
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
                bool blockedByObstacle = IsInsideAnyObstacle(worldX, worldZ, obstacles);
                bool tooSteep = IsTooSteep(worldX, worldZ, heightField, maxWalkableSlope);
                walkable[gx, gz] = !blockedByObstacle && !tooSteep;
            }
        }

        return new ArenaPathGrid(new Vector3(min, 0f, min), width, height, walkable);
    }

    private static bool IsTooSteep(float x, float z, TerrainHeightField heightField, double maxWalkableSlope)
    {
        double slopeX = heightField.Slope(x, z, x + SlopeSampleDistance, z);
        double slopeZ = heightField.Slope(x, z, x, z + SlopeSampleDistance);
        return slopeX > maxWalkableSlope || slopeZ > maxWalkableSlope;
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

    /// <summary>from에서 to까지 걸어갈 수 있는 경로를 월드 좌표 웨이포인트 목록으로
    /// 반환. 경로가 없으면(예: 목표가 걸을 수 없는 지점) null.</summary>
    public List<Vector3>? FindWorldPath(Vector3 from, Vector3 to)
    {
        var path = _astar.FindPath(WorldToGrid(from), WorldToGrid(to));
        if (path is null)
            return null;

        var waypoints = new List<Vector3>(path.Count);
        foreach (var cell in path)
            waypoints.Add(GridToWorld(cell));
        return waypoints;
    }

    private (int X, int Y) WorldToGrid(Vector3 world) => (
        Mathf.Clamp(Mathf.RoundToInt((world.X - _origin.X) / CellSize), 0, _width - 1),
        Mathf.Clamp(Mathf.RoundToInt((world.Z - _origin.Z) / CellSize), 0, _height - 1)
    );

    private Vector3 GridToWorld((int X, int Y) cell) =>
        new(_origin.X + cell.X * CellSize, 0f, _origin.Z + cell.Y * CellSize);
}
