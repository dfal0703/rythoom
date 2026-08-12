using System;
using System.Collections.Generic;

namespace Rythoom.Core.Pathfinding;

/// <summary>
/// 순수 C# 그리드 기반 A* — Godot 타입에 의존하지 않는다(Core 계층). 8방향 이동,
/// 대각선 이동은 가로/세로 코너가 둘 다 막혀 있으면(벽 모서리를 스치듯 통과하는
/// 것 방지) 허용하지 않는다. 정적인 맵 하나에 스폰마다 새로 길찾기를 돌리는 정도의
/// 소규모 사용(적 스폰 시 한 번)을 전제로 한 단순 구현 — 매 프레임 재계산하거나
/// 동적 장애물이 생기면 성능을 다시 봐야 함.
/// </summary>
public sealed class GridAStar
{
    private readonly bool[,] _walkable;
    private readonly int _width;
    private readonly int _height;

    public GridAStar(bool[,] walkable)
    {
        _walkable = walkable;
        _width = walkable.GetLength(0);
        _height = walkable.GetLength(1);
    }

    public List<(int X, int Y)>? FindPath((int X, int Y) start, (int X, int Y) goal)
    {
        if (!InBounds(start) || !InBounds(goal) || !_walkable[start.X, start.Y] || !_walkable[goal.X, goal.Y])
            return null;

        var open = new PriorityQueue<(int X, int Y), double>();
        var cameFrom = new Dictionary<(int, int), (int, int)>();
        var gScore = new Dictionary<(int, int), double> { [start] = 0 };
        open.Enqueue(start, Heuristic(start, goal));
        var visited = new HashSet<(int, int)>();

        while (open.Count > 0)
        {
            var current = open.Dequeue();
            if (current == goal)
                return ReconstructPath(cameFrom, current);

            if (!visited.Add(current))
                continue;

            foreach (var neighbor in Neighbors(current))
            {
                double stepCost = (neighbor.X != current.X && neighbor.Y != current.Y) ? 1.41421356 : 1.0;
                double tentativeG = gScore[current] + stepCost;

                if (!gScore.TryGetValue(neighbor, out double existingG) || tentativeG < existingG)
                {
                    cameFrom[neighbor] = current;
                    gScore[neighbor] = tentativeG;
                    open.Enqueue(neighbor, tentativeG + Heuristic(neighbor, goal));
                }
            }
        }

        return null;
    }

    private IEnumerable<(int X, int Y)> Neighbors((int X, int Y) cell)
    {
        for (int dx = -1; dx <= 1; dx++)
        {
            for (int dy = -1; dy <= 1; dy++)
            {
                if (dx == 0 && dy == 0)
                    continue;

                var next = (cell.X + dx, cell.Y + dy);
                if (!InBounds(next) || !_walkable[next.Item1, next.Item2])
                    continue;

                // 대각선 이동은 지나는 두 축 방향 칸이 둘 다 막혀 있으면 벽 모서리를
                // 스치듯 뚫고 지나가게 되므로 금지한다.
                if (dx != 0 && dy != 0)
                {
                    bool sideA = InBounds((cell.X + dx, cell.Y)) && _walkable[cell.X + dx, cell.Y];
                    bool sideB = InBounds((cell.X, cell.Y + dy)) && _walkable[cell.X, cell.Y + dy];
                    if (!sideA && !sideB)
                        continue;
                }

                yield return next;
            }
        }
    }

    private bool InBounds((int X, int Y) cell) =>
        cell.X >= 0 && cell.X < _width && cell.Y >= 0 && cell.Y < _height;

    private static double Heuristic((int X, int Y) a, (int X, int Y) b) =>
        Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));

    private static List<(int X, int Y)> ReconstructPath(Dictionary<(int, int), (int, int)> cameFrom, (int X, int Y) current)
    {
        var path = new List<(int X, int Y)> { current };
        while (cameFrom.TryGetValue(current, out var previous))
        {
            current = previous;
            path.Add(current);
        }
        path.Reverse();
        return path;
    }
}
