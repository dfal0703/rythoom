using System.Collections.Generic;
using Godot;
using Rythoom.Core.Pathfinding;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// battlemap1의 걸을 수 있는 영역(Floor 사각형 + Corridor 사각형 + Fan 다각형)을
/// 1m 격자로 샘플링해서 Core.Pathfinding.GridAStar에 넘기는 어댑터. 좌표는 전부
/// battlemap1.tscn의 벽(scenes/battlemap1.tscn Walls 참고)을 세울 때 검증해둔 값과
/// 동일한 값을 재사용한다 — 벽 위치와 길찾기 가능 영역이 항상 같은 근거에서 나오게
/// 하기 위해서다. 다른 배틀맵이 생기면 이 클래스도 맵별로 하나씩 늘어날 것.
/// </summary>
public sealed class BattleMapPathGrid
{
    private const float CellSize = 1f;
    private const float MinX = -26f, MaxX = 26f, MinZ = -41f, MaxZ = 11f;

    private static readonly Vector2[] FanPolygonWorld =
    {
        new(-2.0f, -10.0f), new(2.0f, -10.0f), new(24.2669f, -28.6842f), new(21.9059f, -31.205f),
        new(19.2845f, -33.4538f), new(16.4338f, -35.4039f), new(13.3878f, -37.032f), new(10.1826f, -38.3188f),
        new(6.8564f, -39.2491f), new(3.4487f, -39.8117f), new(0.0f, -40.0f), new(-3.4487f, -39.8117f),
        new(-6.8564f, -39.2491f), new(-10.1826f, -38.3188f), new(-13.3878f, -37.032f), new(-16.4338f, -35.4039f),
        new(-19.2845f, -33.4538f), new(-21.9059f, -31.205f), new(-24.2669f, -28.6842f),
    };

    private readonly Vector3 _origin;
    private readonly int _width;
    private readonly int _height;
    private readonly GridAStar _astar;

    private BattleMapPathGrid(Vector3 origin, int width, int height, bool[,] walkable)
    {
        _origin = origin;
        _width = width;
        _height = height;
        _astar = new GridAStar(walkable);
    }

    public static BattleMapPathGrid BuildBattleMap1()
    {
        int width = Mathf.CeilToInt((MaxX - MinX) / CellSize) + 1;
        int height = Mathf.CeilToInt((MaxZ - MinZ) / CellSize) + 1;
        var walkable = new bool[width, height];

        for (int gx = 0; gx < width; gx++)
        {
            for (int gz = 0; gz < height; gz++)
            {
                float worldX = MinX + gx * CellSize;
                float worldZ = MinZ + gz * CellSize;
                walkable[gx, gz] = IsWalkable(worldX, worldZ);
            }
        }

        return new BattleMapPathGrid(new Vector3(MinX, 0f, MinZ), width, height, walkable);
    }

    private static bool IsWalkable(float x, float z)
    {
        bool inFloor = x is >= -7f and <= 7f && z is >= 0f and <= 10f;
        bool inCorridor = x is >= -2f and <= 2f && z is >= -10f and <= 0f;
        return inFloor || inCorridor || InFanPolygon(x, z);
    }

    private static bool InFanPolygon(float x, float z)
    {
        bool inside = false;
        for (int i = 0, j = FanPolygonWorld.Length - 1; i < FanPolygonWorld.Length; j = i++)
        {
            Vector2 pi = FanPolygonWorld[i];
            Vector2 pj = FanPolygonWorld[j];
            bool crosses = pi.Y > z != pj.Y > z;
            if (crosses && x < (pj.X - pi.X) * (z - pi.Y) / (pj.Y - pi.Y) + pi.X)
                inside = !inside;
        }
        return inside;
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
