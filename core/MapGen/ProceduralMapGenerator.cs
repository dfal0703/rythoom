using System;
using System.Collections.Generic;

namespace Rythoom.Core.MapGen;

/// <summary>장애물 하나의 순수 데이터(중심 좌표 + 반경). Godot 타입에 의존하지 않는다 —
/// Adapter 계층(ArenaPathGrid, ProceduralArena)이 이 값을 Vector3/충돌 셰이프로 변환한다.</summary>
public readonly record struct ObstaclePlacement(double X, double Z, double Radius);

/// <summary>
/// 정사각형 오픈 아레나 위에 장애물을 절차적으로 흩뿌리는 순수 C# 생성기. Core
/// 계층이라 Godot 타입에 의존하지 않는다.
///
/// 다트 던지기(dart-throwing) 방식 — 무작위 좌표를 뽑고 최소 간격(MinObstacleSpacing)과
/// 스폰 안전지대(SafeZoneRadius) 조건을 만족할 때만 채택한다. 장애물이 성기게
/// 흩어지는 이 규모(수백 개)에서는 포아송 디스크 샘플링 없이도 충분하다.
/// </summary>
public sealed class ProceduralMapGenerator
{
    public double ArenaHalfSize { get; }
    public double SafeZoneRadius { get; }
    public double MinObstacleSpacing { get; }
    public double ObstacleRadius { get; }

    public ProceduralMapGenerator(double arenaHalfSize, double safeZoneRadius, double minObstacleSpacing, double obstacleRadius)
    {
        ArenaHalfSize = arenaHalfSize;
        SafeZoneRadius = safeZoneRadius;
        MinObstacleSpacing = minObstacleSpacing;
        ObstacleRadius = obstacleRadius;
    }

    /// <summary>같은 seed면 항상 같은 배치를 반환한다. targetCount에 못 미쳐도(장애물이
    /// 빽빽해서 더 못 넣는 경우) maxAttempts에서 멈춘다. heightField/maxSlope를 주면
    /// 경사가 maxSlope를 넘는 후보(언덕 사면)를 제외해 장애물이 평지에만 나게 한다.
    /// cliffMargin(&gt;0)이면 절벽 경계에서 그 거리 안쪽인 후보도 제외한다 — 장애물의
    /// 시각적 크기가 물리 반경보다 클 때, 호출 쪽이 시각적 절반 폭을 넘기면 캐노피가
    /// 절벽에 걸쳐 보이지 않게 된다.</summary>
    public List<ObstaclePlacement> Generate(int seed, int targetCount, TerrainHeightField? heightField = null,
        double maxSlope = double.MaxValue, double cliffMargin = 0, int maxAttempts = 8000)
    {
        var rng = new Random(seed);
        var placements = new List<ObstaclePlacement>(targetCount);
        int attempts = 0;

        while (placements.Count < targetCount && attempts < maxAttempts)
        {
            attempts++;
            double x = (rng.NextDouble() * 2 - 1) * ArenaHalfSize;
            double z = (rng.NextDouble() * 2 - 1) * ArenaHalfSize;

            if (Math.Sqrt(x * x + z * z) < SafeZoneRadius)
                continue;

            if (TooCloseToExisting(placements, x, z))
                continue;

            if (heightField is not null && heightField.SlopeAt(x, z) > maxSlope)
                continue;

            if (heightField is not null && heightField.IsNearCliffEdge(x, z, cliffMargin))
                continue;

            placements.Add(new ObstaclePlacement(x, z, ObstacleRadius));
        }

        return placements;
    }

    private bool TooCloseToExisting(List<ObstaclePlacement> placements, double x, double z)
    {
        foreach (var p in placements)
        {
            double dx = p.X - x, dz = p.Z - z;
            if (Math.Sqrt(dx * dx + dz * dz) < MinObstacleSpacing)
                return true;
        }
        return false;
    }
}
