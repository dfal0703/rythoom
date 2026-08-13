using System;
using System.Collections.Generic;

namespace Rythoom.Core.MapGen;

/// <summary>
/// 순수 C# 2D Perlin 노이즈 기반 지형 높이 필드(megabonk류 언덕/고저차 참고). Core
/// 계층이라 Godot의 FastNoiseLite 대신 직접 구현했다 — Adapter(ProceduralArena)가
/// 이 연속 함수로 메쉬/콜리전을 굽고, EnemySpawner는 스폰 위치의, Enemy는 이동 중
/// 매 프레임 자기 위치의 지면 높이를 여기서 얻는다. 플레이어 스폰 지점(월드
/// 원점)에서 SafeZoneRadius까지는 높이를 0으로 서서히 블렌딩해서, 시작하자마자
/// 경사면에 서 있는 일이 없게 한다.
///
/// 둥근 언덕보다 각진 느낌을 원해서(2026-08-12 피드백) 두 가지를 더한다:
/// 1) **테라스(계단화)** — 연속 높이를 TerraceStep 간격으로 반올림해서, 부드러운
///    곡면 대신 평평한 단(段)과 그 사이의 급격한 턱으로 이루어진 지형을 만든다.
/// 2) **평지 지역 마스크** — 훨씬 넓은 스케일(FlatRegionNoiseScale)의 노이즈로 지도를
///    "언덕 지역"과 "평지 지역"으로 나눠서, 언덕이 지도 전체에 고르게 깔리는 대신
///    완전히 평평한 구간도 섞여서 나오게 한다.
///
/// 테라스 때문에 봉우리/구덩이가 플레이어가 못 오르는 급경사로 완전히 둘러싸여
/// 갇히는 문제가 보고돼(2026-08-13), 생성자에서 한 번 굵은 격자로 연결성을 보정한다
/// (EnsurePeakConnectivity). 처음엔 격자 변(가로/세로) 높이차만 보고 점 하나를
/// 들어올리는 방식으로 했었는데, 실측 결과 두 가지 문제가 또 나왔다:
/// (a) 대각으로 두 모서리는 낮고 반대 두 모서리는 높은 "체커보드" 모양 칸은 변
///     높이차만으론 안 걸리지만 실제 렌더링되는 삼각형(메쉬가 항상 한쪽 대각선으로
///     쪼개짐)은 훨씬 가팔라서 여전히 못 오름 — 그래서 실제 삼각형 법선 기준 경사
///     공식으로 바꿈. (b) 점 하나만 들어올리면 폭이 사실상 격자 한 칸짜리라 오르는
///     중간에 길이 끊기는 느낌이 남 — 그래서 낮은 지점→높은 지점 방향으로 여러 점을
///     일직선으로 이어붙인 완만한 램프(CarveRamp)로 바꿨다. 매 시드 로드 시 1회만
///     도는 CPU 계산이라 런타임 프레임 비용은 없다.
/// </summary>
public sealed class TerrainHeightField
{
    private const int Octaves = 4;
    private const double Persistence = 0.5;
    private const double Lacunarity = 2.0;
    /// <summary>평지/언덕 지역 마스크가 전환되는 폭(정규화 노이즈 값 기준) — 너무 좁으면
    /// 경계가 수직 절벽이 되고, 너무 넓으면 마스크 효과가 흐려져서 평지가 안 생긴다.</summary>
    private const double FlatRegionTransitionWidth = 0.08;
    /// <summary>연결성 보정을 몇 번까지 반복할지 — 램프/평탄화 하나가 다른 경계의 경사를
    /// 살짝 건드려 새로 막힌 곳이 생길 수 있어(2차 효과), 매 회 다시 검사해서 잡는다.</summary>
    private const int MaxConnectivityPasses = 16;
    /// <summary>보정이 경계값에 딱 걸치지 않고 확실히 걸을 수 있는 쪽으로 여유를 두게 하는
    /// 값(m) — 정확히 경계에 맞추면 부동소수점 오차로 몇 패스씩 안 풀리는 경우가 있었다.</summary>
    private const double ConnectivitySafetyMargin = 0.05;

    private readonly int[] _perm = new int[512];
    private readonly double _noiseScale;
    private readonly double _maxHeight;
    private readonly double _safeZoneRadius;
    private readonly double _safeZoneBlend;
    private readonly double _terraceStep;
    private readonly double _flatRegionNoiseScale;
    private readonly double _flatRegionThreshold;

    /// <summary>연결성 보정으로 추가된 국소 융기들 — (중심 X, 중심 Z, 중심에서의 최대
    /// 상승량, 영향 반경). SampleHeight에서 거리 기반 선형 감쇠로 더해진다. 램프는 이
    /// 점들을 일직선으로 촘촘히 이어붙인 것.</summary>
    private readonly List<(double X, double Z, double Delta, double Radius)> _carves = new();

    /// <summary>_carves를 위한 균일 격자 공간 해시 — (셀 X, 셀 Z) → 그 셀에 중심이 있는
    /// carve 인덱스 목록. 경사 기준을 낮출수록(더 많은 지형이 못 걷는 걸로 판정돼) 연결성
    /// 보정이 램프를 훨씬 많이 놓아야 하는데, CarveLift가 매번 _carves 전체를 훑으면
    /// (검사 지점 수 × carve 수)로 비용이 폭증해 시드 하나에 몇 초씩 걸리는 문제가 실측으로
    /// 확인됐다 — 반경이 항상 작아서(CarveCellSize 이하) 주변 3x3 셀만 봐도 놓치지 않는다.</summary>
    private readonly Dictionary<(int, int), List<int>> _carveGrid = new();
    private double _carveCellSize = 2.0;

    private void AddCarve(double x, double z, double delta, double radius)
    {
        int index = _carves.Count;
        _carves.Add((x, z, delta, radius));

        var cell = CarveCellOf(x, z);
        if (!_carveGrid.TryGetValue(cell, out var list))
        {
            list = new List<int>();
            _carveGrid[cell] = list;
        }
        list.Add(index);
    }

    private (int, int) CarveCellOf(double x, double z) =>
        ((int)Math.Floor(x / _carveCellSize), (int)Math.Floor(z / _carveCellSize));

    public TerrainHeightField(int seed, double noiseScale, double maxHeight, double safeZoneRadius, double safeZoneBlend,
        double terraceStep, double flatRegionNoiseScale, double flatRegionThreshold,
        double arenaHalfSize, double maxWalkableSlope, double connectivityGridStep)
    {
        _noiseScale = Math.Max(noiseScale, 0.001);
        _maxHeight = maxHeight;
        _safeZoneRadius = safeZoneRadius;
        _safeZoneBlend = Math.Max(safeZoneBlend, 0.001);
        _terraceStep = terraceStep;
        _flatRegionNoiseScale = Math.Max(flatRegionNoiseScale, 0.001);
        _flatRegionThreshold = flatRegionThreshold;

        var basePerm = new int[256];
        for (int i = 0; i < 256; i++)
            basePerm[i] = i;

        var rng = new Random(seed);
        for (int i = 255; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (basePerm[i], basePerm[j]) = (basePerm[j], basePerm[i]);
        }
        for (int i = 0; i < 512; i++)
            _perm[i] = basePerm[i & 255];

        if (arenaHalfSize > 0.001 && maxWalkableSlope > 0.001 && connectivityGridStep > 0.001)
            EnsurePeakConnectivity(arenaHalfSize, maxWalkableSlope, connectivityGridStep);
    }

    /// <summary>월드 좌표(x,z)의 지형 높이(y). fBm(옥타브 합산 Perlin 노이즈)로 기본 높이를
    /// 구하고, 넓은 스케일의 마스크로 일부 지역을 평지로 누른 뒤, 그 결과를 계단 형태로
    /// 반올림해서 각진 단(段) 지형을 만든다. 스폰 안전지대 안쪽은 항상 0으로 블렌딩한다.
    /// 마지막으로 연결성 보정(있다면)을 더한다.</summary>
    public double SampleHeight(double worldX, double worldZ)
    {
        double height = SampleHillHeight(worldX, worldZ) * FlatRegionMask(worldX, worldZ);

        if (_terraceStep > 0.001)
            height = Math.Round(height / _terraceStep) * _terraceStep;

        double distFromSpawn = Math.Sqrt(worldX * worldX + worldZ * worldZ);
        double flatten = SmoothStep(_safeZoneRadius, _safeZoneRadius + _safeZoneBlend, distFromSpawn);
        height *= flatten;

        return height + CarveLift(worldX, worldZ);
    }

    /// <summary>이 지점 주변의 대략적인 경사(수평 거리당 높이 차 비율) — 나무 등 장애물을
    /// 평지에만 배치하는 데 쓴다(ProceduralMapGenerator). 장애물 배치는 촘촘한 정밀도가
    /// 필요 없어서 사방 1m 지점과의 높이차 중 최댓값으로 근사한다.</summary>
    public double SlopeAt(double worldX, double worldZ)
    {
        const double delta = 1.0;
        double center = SampleHeight(worldX, worldZ);
        double dx = Math.Abs(SampleHeight(worldX + delta, worldZ) - center);
        double dz = Math.Abs(SampleHeight(worldX, worldZ + delta) - center);
        return Math.Max(dx, dz) / delta;
    }

    /// <summary>이 칸(격자 한 변 길이 step)의 실제 렌더링되는 두 삼각형
    /// (Ta=(p00,p11,p10), Tb=(p00,p01,p11) — ProceduralArena.BuildTerrain과 동일한
    /// 대각선 분할) 각각의 경사(수평/수직 비율)를 계산한다. 네 모서리 높이차를 단순
    /// 비교하는 것과 달리 삼각형 법선을 그대로 반영하므로, 대각으로 두 모서리는 낮고
    /// 반대 두 모서리는 높은 "체커보드" 모양처럼 변 높이차만으론 안 걸리는 가파른 면도
    /// 정확히 잡아낸다(2026-08-13 실측으로 확인된 문제).</summary>
    public static (double SlopeA, double SlopeB) QuadTriangleSlopes(double h00, double h10, double h01, double h11, double step)
    {
        double slopeA = Math.Sqrt((h10 - h00) * (h10 - h00) + (h10 - h11) * (h10 - h11)) / step;
        double slopeB = Math.Sqrt((h01 - h11) * (h01 - h11) + (h01 - h00) * (h01 - h00)) / step;
        return (slopeA, slopeB);
    }

    private double SampleHillHeight(double worldX, double worldZ)
    {
        double amplitude = 1.0, frequency = 1.0, sum = 0.0, maxAmplitude = 0.0;
        for (int octave = 0; octave < Octaves; octave++)
        {
            sum += Perlin(worldX / _noiseScale * frequency, worldZ / _noiseScale * frequency) * amplitude;
            maxAmplitude += amplitude;
            amplitude *= Persistence;
            frequency *= Lacunarity;
        }

        double normalized = maxAmplitude > 0 ? sum / maxAmplitude : 0.0; // 대략 [-1, 1]
        return normalized * _maxHeight;
    }

    /// <summary>0(완전 평지)~1(완전 언덕) 사이의 마스크. 언덕 노이즈와는 훨씬 넓은
    /// 스케일로 따로 샘플링해서, 개별 언덕보다 몇 배 큰 "평지 지역/언덕 지역" 덩어리가
    /// 지도에 섞여 나오게 한다(같은 순열 테이블을 쓰지만 주파수가 달라 패턴은 달라진다).</summary>
    private double FlatRegionMask(double worldX, double worldZ)
    {
        double n = Perlin(worldX / _flatRegionNoiseScale, worldZ / _flatRegionNoiseScale);
        double normalized01 = (n + 1.0) * 0.5;
        return SmoothStep(_flatRegionThreshold - FlatRegionTransitionWidth, _flatRegionThreshold + FlatRegionTransitionWidth, normalized01);
    }

    /// <summary>이 지점 근처의 연결성 보정이 주는 추가 높이. 각 보정점 중심에서 Delta만큼
    /// 들어 올리고 Radius까지 선형으로 0에 수렴한다. 여러 보정점이 겹치면 합치지 않고
    /// 가장 강한 것 하나만 적용해(Max) 겹침으로 인한 과도한 솟음을 막는다 — 램프는 이
    /// 보정점을 촘촘히 일직선으로 배치해서 만들어지므로 자연스럽게 서로 겹친다.</summary>
    private double CarveLift(double worldX, double worldZ)
    {
        if (_carves.Count == 0)
            return 0.0;

        double lift = 0.0;
        var (cx, cz) = CarveCellOf(worldX, worldZ);
        for (int dz = -1; dz <= 1; dz++)
        {
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!_carveGrid.TryGetValue((cx + dx, cz + dz), out var indices))
                    continue;

                foreach (int index in indices)
                {
                    var carve = _carves[index];
                    double ddx = worldX - carve.X, ddz = worldZ - carve.Z;
                    double dist = Math.Sqrt(ddx * ddx + ddz * ddz);
                    if (dist >= carve.Radius)
                        continue;

                    double influence = 1.0 - dist / carve.Radius;
                    double candidate = carve.Delta * influence;
                    if (candidate > lift)
                        lift = candidate;
                }
            }
        }
        return lift;
    }

    /// <summary>스폰 지점(월드 원점)에서 모든 봉우리까지 걸어서 갈 수 있는 경사
    /// (maxWalkableSlope 이하)의 경로가 있는지 보정한다. 매 패스마다 두 단계로 동작:
    /// (1) 모든 칸을 돌며 실제 삼각형 경사(QuadTriangleSlopes)가 기준을 넘는 "체커보드"형
    /// 칸을 국소적으로 평탄화하고 (SmoothSteepTriangleQuads — 위 클래스 주석 (a) 참고),
    /// (2) 격자 정점을 Union-Find로 묶어 스폰에서 못 닿는 성분이 있으면 Kruskal 방식으로
    /// 가장 싼 지점(초과 경사가 가장 작은 인접 정점 쌍)부터 낮은 쪽에서 높은 쪽으로 곧은
    /// 램프를 놓는다(CarveRamp — (b) 참고). 정점 쌍 기준으로 검사하는 이유는 격차 폭 전체를
    /// 한 번에 계산해서(높은 쪽 정점까지의 실제 높이차) 램프 하나로 넓은 절벽도 한 번에
    /// 건너뛸 수 있기 때문 — 칸(quad) 단위로 하나하나 잇는 방식은 정확하지만 넓은 절벽에서
    /// 칸마다 개별 보정이 필요해 생성 시간이 급격히 늘어나는 문제가 있었다(실측 확인).
    /// 완전히 연결되거나 더 손댈 게 없으면 멈춘다.</summary>
    private void EnsurePeakConnectivity(double arenaHalfSize, double maxWalkableSlope, double step)
    {
        int res = Math.Max(2, (int)Math.Round(arenaHalfSize * 2.0 / step) + 1);
        double min = -arenaHalfSize;
        // 이 인스턴스에서 나오는 carve 반경은 항상 step의 비율이라(점 보정 step*0.5, 램프
        // 보정 step*0.32) 셀 크기를 step으로 잡으면(반경의 2배 이상) 3x3 이웃 셀만 봐도
        // 절대 놓치지 않는다 — CarveLift 주석 참고.
        _carveCellSize = step;
        int SpawnIndex()
        {
            int xi = Math.Clamp((int)Math.Round((0.0 - min) / step), 0, res - 1);
            int zi = Math.Clamp((int)Math.Round((0.0 - min) / step), 0, res - 1);
            return zi * res + xi;
        }

        for (int pass = 0; pass < MaxConnectivityPasses; pass++)
        {
            var heights = new double[res * res];
            for (int zi = 0; zi < res; zi++)
                for (int xi = 0; xi < res; xi++)
                    heights[zi * res + xi] = SampleHeight(min + xi * step, min + zi * step);

            bool anyCarved = SmoothSteepTriangleQuads(heights, res, min, step, maxWalkableSlope);

            var parent = new int[res * res];
            for (int i = 0; i < parent.Length; i++)
                parent[i] = i;

            int Find(int a)
            {
                while (parent[a] != a)
                {
                    parent[a] = parent[parent[a]];
                    a = parent[a];
                }
                return a;
            }
            void Union(int a, int b)
            {
                a = Find(a);
                b = Find(b);
                if (a != b)
                    parent[a] = b;
            }

            var blocked = new List<(int A, int B, double Excess)>();
            for (int zi = 0; zi < res; zi++)
            {
                for (int xi = 0; xi < res; xi++)
                {
                    int idx = zi * res + xi;
                    if (xi + 1 < res)
                    {
                        int right = zi * res + (xi + 1);
                        double dh = Math.Abs(heights[idx] - heights[right]);
                        if (dh <= maxWalkableSlope * step)
                            Union(idx, right);
                        else
                            blocked.Add((idx, right, dh - maxWalkableSlope * step));
                    }
                    if (zi + 1 < res)
                    {
                        int down = (zi + 1) * res + xi;
                        double dh = Math.Abs(heights[idx] - heights[down]);
                        if (dh <= maxWalkableSlope * step)
                            Union(idx, down);
                        else
                            blocked.Add((idx, down, dh - maxWalkableSlope * step));
                    }
                    // 대각(p00-p11, 실제 메쉬가 항상 이 대각선으로 갈라짐)도 검사한다 — 가로/세로
                    // 변이 전부 괜찮아도 대각으로 어긋난 "체커보드" 칸은 실제 삼각형이 훨씬 가파를
                    // 수 있다(위 클래스 주석 (a)). SmoothSteepTriangleQuads가 국소적으로 이런
                    // 칸을 다듬긴 하지만, 대각 간격 자체가 너무 크면(넓은 절벽이 대각으로 걸친
                    // 경우) 국소 평탄화만으론 못 풀 수 있어 여기서도 정식으로 램프를 놓는다.
                    // 대각 거리는 step*sqrt2라 허용 높이차도 그만큼 넓게 잡는다.
                    if (xi + 1 < res && zi + 1 < res)
                    {
                        int diag = (zi + 1) * res + (xi + 1);
                        double diagLimit = maxWalkableSlope * step * 1.4142135623730951;
                        double dh = Math.Abs(heights[idx] - heights[diag]);
                        if (dh <= diagLimit)
                            Union(idx, diag);
                        else
                            blocked.Add((idx, diag, dh - diagLimit));
                    }
                }
            }

            // 여기까지는 "자연적으로" 걸을 수 있는 인접 칸만 이어붙인 상태 — 이 시점에
            // 스폰이 전체 격자를 이미 덮고 있으면 램프 없이도 다 갈 수 있다는 뜻이므로
            // 더 손댈 필요가 없다. (Kruskal 강제 병합 이후 상태로 판정하면 그래프 구조상
            // 항상 "연결됨"으로 나와 버려서 실제 검증이 안 되므로, 반드시 이 시점에 확인.)
            int mainRoot = Find(SpawnIndex());
            bool alreadyConnected = true;
            for (int i = 0; i < parent.Length && alreadyConnected; i++)
                if (Find(i) != mainRoot)
                    alreadyConnected = false;

            if (!alreadyConnected)
            {
                blocked.Sort((p, q) => p.Excess.CompareTo(q.Excess));
                foreach (var (a, b, _) in blocked)
                {
                    if (Find(a) == Find(b))
                        continue;

                    Union(a, b);
                    anyCarved = true;

                    int lowIdx = heights[a] <= heights[b] ? a : b;
                    int hiIdx = lowIdx == a ? b : a;
                    double targetHeight = heights[hiIdx] - maxWalkableSlope * step;
                    double totalDelta = targetHeight - heights[lowIdx];
                    if (totalDelta > 0.0)
                    {
                        int lowXi = lowIdx % res, lowZi = lowIdx / res;
                        int hiXi = hiIdx % res, hiZi = hiIdx / res;
                        CarveRamp(min + lowXi * step, min + lowZi * step, min + hiXi * step, min + hiZi * step,
                            heights[lowIdx], totalDelta, maxWalkableSlope, step);
                    }
                }
            }

            if (alreadyConnected || !anyCarved)
                break;
        }
    }

    /// <summary>대각으로 뒤틀린("체커보드") 칸 — 격자 변 높이차만으론 안 걸리지만 실제
    /// 삼각형 경사(QuadTriangleSlopes)는 기준을 넘는 칸 — 을 찾아 가장 낮은 모서리를 나머지
    /// 세 모서리 평균 높이 근처까지 들어올려 국소적으로 평탄화한다. 봉우리 쪽 모서리는
    /// 건드리지 않고 항상 낮은 쪽만 들어올린다. 넓은 절벽 전체를 이어붙이는 CarveRamp와
    /// 달리 칸 하나짜리 국소 보정이라 비용이 저렴하다. 하나라도 고쳤으면 true.</summary>
    private bool SmoothSteepTriangleQuads(double[] heights, int res, double min, double step, double maxWalkableSlope)
    {
        bool anyCarved = false;
        for (int zi = 0; zi < res - 1; zi++)
        {
            for (int xi = 0; xi < res - 1; xi++)
            {
                double h00 = heights[zi * res + xi];
                double h10 = heights[zi * res + (xi + 1)];
                double h01 = heights[(zi + 1) * res + xi];
                double h11 = heights[(zi + 1) * res + (xi + 1)];

                var (slopeA, slopeB) = QuadTriangleSlopes(h00, h10, h01, h11, step);
                if (slopeA <= maxWalkableSlope && slopeB <= maxWalkableSlope)
                    continue;

                double[] corners = { h00, h10, h01, h11 };
                int lowI = 0;
                for (int i = 1; i < 4; i++)
                    if (corners[i] < corners[lowI])
                        lowI = i;

                double delta = RequiredCornerRaise(corners, lowI, step, maxWalkableSlope) + ConnectivitySafetyMargin;
                if (delta <= ConnectivitySafetyMargin)
                    continue;

                (double cx, double cz) = lowI switch
                {
                    0 => (min + xi * step, min + zi * step),
                    1 => (min + (xi + 1) * step, min + zi * step),
                    2 => (min + xi * step, min + (zi + 1) * step),
                    _ => (min + (xi + 1) * step, min + (zi + 1) * step),
                };
                AddCarve(cx, cz, delta, step * 0.5);
                anyCarved = true;
            }
        }
        return anyCarved;
    }

    /// <summary>corners[cornerIdx](네 모서리 중 하나, 0=h00/1=h10/2=h01/3=h11)만 들어올려서
    /// 그 모서리가 관여하는 삼각형(들)의 경사가 threshold(비율) 이하가 되게 하는 데 필요한
    /// 최소 상승량을 정확히 계산한다. "평균으로 대충 올리기"는 반대쪽 두 모서리끼리 이미
    /// 너무 벌어져 있으면(대각선 방향 격차) 아무리 올려도 못 고치는 경우가 있어서
    /// (2026-08-13 실측 확인 — 실측 없이 공식만 보고는 못 잡아냈을 문제) 삼각형 법선 공식을
    /// 그대로 풀어 필요한 값을 구한다. 수학적으로 이 모서리만으론 절대 못 맞추는 경우
    /// (반대쪽 두 모서리 자체가 이미 너무 벌어짐)엔 그나마 가장 덜 가팔라지는 값까지만
    /// 올린다 — 나머지는 벡터 Kruskal의 대각선 검사가 별도로 처리한다.</summary>
    private static double RequiredCornerRaise(double[] corners, int cornerIdx, double step, double maxWalkableSlope)
    {
        double h00 = corners[0], h10 = corners[1], h01 = corners[2], h11 = corners[3];
        double t = maxWalkableSlope * step;
        double original = corners[cornerIdx];
        double target = original;

        switch (cornerIdx)
        {
            case 0: // h00: Ta의 (h10-h00), Tb의 (h01-h00)
            {
                double la = SafeSqrt(t * t - (h10 - h11) * (h10 - h11));
                double lb = SafeSqrt(t * t - (h01 - h11) * (h01 - h11));
                target = Math.Max(target, Math.Max(h10 - la, h01 - lb));
                break;
            }
            case 3: // h11: Ta의 (h10-h11), Tb의 (h01-h11)
            {
                double la = SafeSqrt(t * t - (h10 - h00) * (h10 - h00));
                double lb = SafeSqrt(t * t - (h01 - h00) * (h01 - h00));
                target = Math.Max(target, Math.Max(h10 - la, h01 - lb));
                break;
            }
            case 1: // h10: Ta 하나에서 (h10-h00)와 (h10-h11) 둘 다에 관여 — 2차식을 직접 푼다.
            {
                double disc = 2.0 * t * t - (h00 - h11) * (h00 - h11);
                if (disc >= 0.0)
                {
                    double root = ((h00 + h11) - Math.Sqrt(disc)) / 2.0;
                    target = Math.Max(target, root);
                }
                else
                {
                    // h00-h11 자체가 이미 너무 벌어져 이 칸만으론 못 고침 — 그나마 최선인
                    // 중간점까지만 올린다.
                    target = Math.Max(target, (h00 + h11) / 2.0);
                }
                break;
            }
            default: // 2 => h01: Tb 하나에서 (h01-h11)와 (h01-h00) 둘 다에 관여.
            {
                double disc = 2.0 * t * t - (h00 - h11) * (h00 - h11);
                if (disc >= 0.0)
                {
                    double root = ((h00 + h11) - Math.Sqrt(disc)) / 2.0;
                    target = Math.Max(target, root);
                }
                else
                {
                    target = Math.Max(target, (h00 + h11) / 2.0);
                }
                break;
            }
        }

        return Math.Max(0.0, target - original);
    }

    private static double SafeSqrt(double x) => x > 0.0 ? Math.Sqrt(x) : 0.0;

    /// <summary>낮은 지점에서 높은 지점 방향으로 곧게 뻗는 오르막 램프를 깎는다. 점 하나만
    /// 들어올리면 폭이 격자 한 칸뿐이라 오르다 길이 끊기는 느낌이 나서(2026-08-13 사용자
    /// 피드백), 낮은 지점부터 높은 지점을 지나 조금 더 간 지점까지 여러 점을 촘촘한
    /// 간격(step의 0.4배)으로 일직선 배치해 하나의 완만한 경사로를 만든다. 필요한 최소
    /// 거리(totalDelta/maxWalkableSlope)보다 30% 더 길게 잡아서 실제 경사가 기준보다
    /// 확실히 완만하도록 여유를 둔다.</summary>
    private void CarveRamp(double lowX, double lowZ, double hiX, double hiZ, double lowHeight, double totalDelta,
        double maxWalkableSlope, double step)
    {
        double dx = hiX - lowX, dz = hiZ - lowZ;
        double dirLen = Math.Sqrt(dx * dx + dz * dz);
        if (dirLen < 1e-6)
            return;
        double dirX = dx / dirLen, dirZ = dz / dirLen;

        double rampRun = Math.Max(step * 3.0, totalDelta / maxWalkableSlope * 1.3);
        double spacing = step * 0.4;
        int sampleCount = Math.Max(2, (int)Math.Ceiling(rampRun / spacing));

        for (int i = 0; i <= sampleCount; i++)
        {
            double t = (double)i / sampleCount;
            double dist = t * rampRun;
            double px = lowX + dirX * dist;
            double pz = lowZ + dirZ * dist;

            double targetHeight = lowHeight + t * totalDelta;
            double current = SampleHeight(px, pz);
            double pointDelta = targetHeight - current + ConnectivitySafetyMargin;
            if (pointDelta > 0.0)
                AddCarve(px, pz, pointDelta, spacing * 0.8);
        }
    }

    private static double SmoothStep(double edge0, double edge1, double x)
    {
        double t = Math.Clamp((x - edge0) / (edge1 - edge0), 0.0, 1.0);
        return t * t * (3.0 - 2.0 * t);
    }

    private double Perlin(double x, double y)
    {
        int xi = (int)Math.Floor(x) & 255;
        int yi = (int)Math.Floor(y) & 255;
        double xf = x - Math.Floor(x);
        double yf = y - Math.Floor(y);

        double u = Fade(xf);
        double v = Fade(yf);

        int aa = _perm[_perm[xi] + yi];
        int ab = _perm[_perm[xi] + yi + 1];
        int ba = _perm[_perm[xi + 1] + yi];
        int bb = _perm[_perm[xi + 1] + yi + 1];

        double x1 = Lerp(Grad(aa, xf, yf), Grad(ba, xf - 1, yf), u);
        double x2 = Lerp(Grad(ab, xf, yf - 1), Grad(bb, xf - 1, yf - 1), u);
        return Lerp(x1, x2, v);
    }

    private static double Fade(double t) => t * t * t * (t * (t * 6 - 15) + 10);
    private static double Lerp(double a, double b, double t) => a + t * (b - a);

    private static double Grad(int hash, double x, double y)
    {
        int h = hash & 7;
        double u = h < 4 ? x : y;
        double v = h < 4 ? y : x;
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }
}
