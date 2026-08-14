using System;
using System.Collections.Generic;

namespace Rythoom.Core.MapGen;

/// <summary>장애물 하나의 순수 데이터(중심 좌표 + 반경). Godot 타입에 의존하지 않는다 —
/// Adapter 계층(ArenaPathGrid, ProceduralArena)이 이 값을 Vector3/충돌 셰이프로 변환한다.</summary>
public readonly record struct ObstaclePlacement(double X, double Z, double Radius);

/// <summary>
/// 정사각형 오픈 아레나 위에 장애물을 절차적으로 흩뿌리는 순수 C# 생성기(megabonk류
/// 핵앤슬래시 아레나 참고). Core 계층이라 Godot 타입에 의존하지 않는다 — 기존
/// 디펜스용 BattleMapPathGrid(손으로 그린 Floor/Corridor/Fan 좌표, 폐기됨)를 대체하는
/// 절차적 맵 생성의 시작점.
///
/// 알고리즘은 다트 던지기(dart-throwing) 방식 — 무작위 좌표를 뽑고 최소 간격
/// 조건(MinObstacleSpacing)과 스폰 안전지대(SafeZoneRadius)를 만족할 때만 채택한다.
/// 장애물이 성기게 흩어지는 이 정도 규모(수백 개)에서는 포아송 디스크 샘플링 같은
/// 정교한 알고리즘 없이도 충분하고, 구현이 훨씬 단순하다.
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

    /// <summary>같은 seed면 항상 같은 배치를 반환한다(재현 가능한 런 시드용).
    /// targetCount에 못 미쳐도(장애물이 빽빽해서 더 못 넣는 경우) maxAttempts에서 멈춘다.
    /// heightField/maxSlope를 주면 그 지점 경사가 maxSlope를 넘는 곳(언덕 사면)은 후보에서
    /// 제외한다 — 나무 등 장애물이 평지에만 나게 하기 위해서(2026-08-13 사용자 요청).
    /// cliffMargin(&gt;0)을 주면 절벽 경계(청크 단이 다르고 램프가 아닌 경계)에서 그 거리
    /// 안쪽인 후보도 제외한다 — 장애물의 시각적 크기가 물리 반경보다 커서(Adapter의
    /// TreeVisualScale) SlopeAt만으로는 나무가 절벽에 걸쳐 보이는 걸 못 막기 때문이다
    /// (2026-08-14 사용자 요청). 호출 쪽이 스프라이트 절반 폭 정도를 넘겨줘야 한다.
    /// 경사/절벽 검사로 후보가 더 많이 걸러지는 만큼 기본 maxAttempts를 넉넉히 잡았다.</summary>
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
