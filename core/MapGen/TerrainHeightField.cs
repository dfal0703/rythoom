using System;
using System.Collections.Generic;
using System.Linq;

namespace Rythoom.Core.MapGen;

/// <summary>
/// 순수 C# 청크 기반 지형 높이 필드(2026-08-13 재설계 — megabonk류 "대부분 절벽,
/// 군데군데 오르막길" 지형 참고). Core 계층이라 Godot 타입에 의존하지 않는다.
///
/// 예전엔 연속 Perlin 노이즈로 지형을 만들고 나서 "걸을 수 있는 경로가 있는지" 사후에
/// 격자 정점 단위로 검사/보정하는 방식이었는데(EnsurePeakConnectivity), 정점-변 근사가
/// 실제 삼각형 경사와 완전히 일치하지 않아 "그래프상으론 연결됐지만 실제로는 못 걷는 칸"이
/// 남는 근본적인 한계가 있었다(경사 기준을 낮출수록 심해짐 — 실측으로 확인). 그래서
/// 접근을 뒤집었다: 처음부터 연결성이 보장되도록 설계하고 나서 지형을 만든다.
///
/// 1) 아레나를 정사각형 청크(ChunkSize)로 나누고, 각 청크에 정수 "단" 높이(Tier ×
///    HeightStep)를 저-주파수 노이즈로 배정한다 — 완만하게 이어지는 넓은 평지/고지대
///    덩어리가 생긴다.
/// 2) 인접 청크끼리 단 차이가 MaxAdjacentTierJump를 넘으면 낮은 쪽으로 깎아서(이완법)
///    한 청크 폭 안에 램프가 확실히 들어가게 만든다.
/// 3) 청크를 노드로, 인접 청크 쌍을 변으로 하는 그래프에서 같은 단끼리는 이미 이어진
///    걸로 보고(평지), 단이 다른 변은 전부 "절벽" 후보로 두고 Kruskal MST로 스폰 청크에서
///    모든 청크까지 닿는 데 필요한 최소한의 변만 "램프"로 승격한다 — 나머지 절벽 후보는
///    그대로 절벽으로 남는다. 청크 그래프는 격자라 항상 완전히 연결되어 있으므로(4방향
///    인접) MST 한 번으로 스폰에서 모든 청크까지 도달 가능함이 수학적으로 보장된다 —
///    예전처럼 여러 패스를 돌며 "이 정도면 됐겠지" 근사할 필요가 없다.
/// 4) 램프로 승격된 경계는 그 경계를 중심으로 한 폭(RampHalfWidth, 높이차와
///    MaxWalkableSlope로 계산 — 항상 청크 폭 안에 들어가도록 MaxAdjacentTierJump로 상한을
///    걸어둠)만큼 부드럽게 두 청크 높이를 보간한다. 나머지 경계(절벽)는 그냥 청크 경계에서
///    뚝 끊기게 둔다 — 지형 메쉬가 TerrainStep 간격으로 샘플링되므로 실제로는 한두 칸
///    폭의 매우 가파른(하지만 유한한) 벽으로 렌더링/충돌된다.
/// </summary>
public sealed class TerrainHeightField
{
    /// <summary>인접 청크 이완(erosion) 패스를 몇 번까지 돌릴지 — 작은 격자(수백 청크)라
    /// 금방 수렴하지만 안전하게 여유를 둔다.</summary>
    private const int MaxRelaxationPasses = 30;
    /// <summary>램프 폭 계산에 곱하는 여유 배율 — 정확히 경계 경사에 맞추면 부동소수점
    /// 오차로 살짝 넘는 경우가 있어서(2026-08-13 이전 설계에서 실측 확인) 여유를 둔다.</summary>
    private const double RampSafetyMargin = 1.3;

    private readonly int[] _perm = new int[512];
    private readonly double _min;
    private readonly double _chunkSize;
    private readonly double _heightStep;
    private readonly double _maxWalkableSlope;
    private readonly int _chunksPerSide;
    private readonly int[,] _tier;
    /// <summary>_rampEast[cx,cz] == true면 (cx,cz)와 (cx+1,cz) 사이 경계가 램프.</summary>
    private readonly bool[,] _rampEast;
    /// <summary>_rampNorth[cx,cz] == true면 (cx,cz)와 (cx,cz+1) 사이 경계가 램프.</summary>
    private readonly bool[,] _rampNorth;

    /// <summary>MST가 요구하는 최소 램프 개수(componentCount - 1) 대비, 추가로 더 승격할
    /// 보너스 램프 비율 — "갈색길이 너무 적다"는 피드백(2026-08-13)으로 추가했다. 넓은
    /// 평지 덩어리(componentCount, 같은 단끼리 뭉친 개수)가 많을수록 보너스도 비례해서
    /// 늘어나되, 과해지지 않도록 작은 값으로 잡는다. BuildConnectivity 참고.</summary>
    private readonly double _bonusRampRatio;
    /// <summary>Perlin 순열 셔플에 쓴 것과 같은 시드 기반 RNG를 BuildConnectivity의 후보
    /// 섞기에도 재사용 — 시드 하나면 항상 같은 맵이 나오는 재현성을 유지하면서, 매
    /// 호출마다 다른 결과가 나오지 않게 한다.</summary>
    private readonly Random _rng;

    public TerrainHeightField(int seed, double arenaHalfSize, double chunkSize, double heightStep,
        int maxTierMagnitude, int maxAdjacentTierJump, double maxWalkableSlope, double safeZoneRadius,
        double noiseScale, double bonusRampRatio = 0.15)
    {
        _min = -arenaHalfSize;
        _chunkSize = Math.Max(chunkSize, 1.0);
        _heightStep = heightStep;
        _maxWalkableSlope = Math.Max(maxWalkableSlope, 0.001);
        _chunksPerSide = Math.Max(1, (int)Math.Ceiling(arenaHalfSize * 2.0 / _chunkSize));
        _bonusRampRatio = Math.Max(bonusRampRatio, 0.0);
        _rng = new Random(seed);

        var basePerm = new int[256];
        for (int i = 0; i < 256; i++)
            basePerm[i] = i;
        for (int i = 255; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (basePerm[i], basePerm[j]) = (basePerm[j], basePerm[i]);
        }
        for (int i = 0; i < 512; i++)
            _perm[i] = basePerm[i & 255];

        _tier = new int[_chunksPerSide, _chunksPerSide];
        GenerateTiers(Math.Max(noiseScale, 0.001), maxTierMagnitude, safeZoneRadius);
        RelaxAdjacentJumps(Math.Max(maxAdjacentTierJump, 0));

        _rampEast = new bool[_chunksPerSide, _chunksPerSide];
        _rampNorth = new bool[_chunksPerSide, _chunksPerSide];
        BuildConnectivity();
    }

    /// <summary>월드 좌표(x,z)의 지형 높이(y). 자기 칸의 단 높이가 기본값이고, 그 칸의
    /// 네 경계 중 램프로 승격된 경계 근처면 이웃 칸 높이로 부드럽게 보간한다.</summary>
    public double SampleHeight(double worldX, double worldZ)
    {
        int cx = ChunkIndex(worldX);
        int cz = ChunkIndex(worldZ);
        double baseHeight = TierHeight(cx, cz);
        double height = baseHeight;

        double chunkMinX = _min + cx * _chunkSize;
        double chunkMinZ = _min + cz * _chunkSize;

        if (cx + 1 < _chunksPerSide && _rampEast[cx, cz])
        {
            double boundaryX = chunkMinX + _chunkSize;
            double neighborHeight = TierHeight(cx + 1, cz);
            double halfWidth = RampHalfWidth(baseHeight, neighborHeight);
            if (worldX >= boundaryX - halfWidth)
            {
                double t = Math.Clamp((worldX - (boundaryX - halfWidth)) / (2.0 * halfWidth), 0.0, 1.0);
                height = Lerp(baseHeight, neighborHeight, SmoothStep01(t));
            }
        }
        if (cx - 1 >= 0 && _rampEast[cx - 1, cz])
        {
            double boundaryX = chunkMinX;
            double neighborHeight = TierHeight(cx - 1, cz);
            double halfWidth = RampHalfWidth(baseHeight, neighborHeight);
            if (worldX <= boundaryX + halfWidth)
            {
                double t = Math.Clamp((worldX - (boundaryX - halfWidth)) / (2.0 * halfWidth), 0.0, 1.0);
                height = Lerp(neighborHeight, baseHeight, SmoothStep01(t));
            }
        }
        if (cz + 1 < _chunksPerSide && _rampNorth[cx, cz])
        {
            double boundaryZ = chunkMinZ + _chunkSize;
            double neighborHeight = TierHeight(cx, cz + 1);
            double halfWidth = RampHalfWidth(baseHeight, neighborHeight);
            if (worldZ >= boundaryZ - halfWidth)
            {
                double t = Math.Clamp((worldZ - (boundaryZ - halfWidth)) / (2.0 * halfWidth), 0.0, 1.0);
                height = Lerp(baseHeight, neighborHeight, SmoothStep01(t));
            }
        }
        if (cz - 1 >= 0 && _rampNorth[cx, cz - 1])
        {
            double boundaryZ = chunkMinZ;
            double neighborHeight = TierHeight(cx, cz - 1);
            double halfWidth = RampHalfWidth(baseHeight, neighborHeight);
            if (worldZ <= boundaryZ + halfWidth)
            {
                double t = Math.Clamp((worldZ - (boundaryZ - halfWidth)) / (2.0 * halfWidth), 0.0, 1.0);
                height = Lerp(neighborHeight, baseHeight, SmoothStep01(t));
            }
        }

        return height;
    }

    /// <summary>이 지점 주변의 대략적인 경사(수평 거리당 높이 차 비율) — 나무 등 장애물을
    /// 평지에만 배치하는 데 쓴다(ProceduralMapGenerator).</summary>
    public double SlopeAt(double worldX, double worldZ)
    {
        const double delta = 1.0;
        double center = SampleHeight(worldX, worldZ);
        double dx = Math.Abs(SampleHeight(worldX + delta, worldZ) - center);
        double dz = Math.Abs(SampleHeight(worldX, worldZ + delta) - center);
        return Math.Max(dx, dz) / delta;
    }

    /// <summary>이 지점이 절벽 경계(단이 다르고 램프로 승격되지 않아 청크 경계에서 뚝
    /// 끊기는 경계)에서 margin 거리 안쪽인지. SlopeAt은 트리 "밑동" 한 점의 국소 경사만
    /// 보므로, 밑동 자체는 평지라도 절벽 바로 옆이면 통과했다 — 나무 빌보드 스프라이트의
    /// 시각적 폭이 충돌 반경(ObstacleRadius)보다 훨씬 커서(ProceduralArena.TreeVisualScale
    /// 참고) 절벽에 걸쳐 보이는 문제가 있었다(2026-08-14 사용자 요청). 청크 경계까지의
    /// 실제 거리를 직접 재서, 호출 쪽이 나무의 시각적 반경만큼 margin을 주면 캐노피가
    /// 절벽을 넘어가지 않게 보장한다.</summary>
    public bool IsNearCliffEdge(double worldX, double worldZ, double margin)
    {
        if (margin <= 0.0)
            return false;

        int cx = ChunkIndex(worldX);
        int cz = ChunkIndex(worldZ);
        double chunkMinX = _min + cx * _chunkSize;
        double chunkMinZ = _min + cz * _chunkSize;
        double chunkMaxX = chunkMinX + _chunkSize;
        double chunkMaxZ = chunkMinZ + _chunkSize;

        if (IsCliffEast(cx, cz) && chunkMaxX - worldX < margin) return true;
        if (IsCliffWest(cx, cz) && worldX - chunkMinX < margin) return true;
        if (IsCliffNorth(cx, cz) && chunkMaxZ - worldZ < margin) return true;
        if (IsCliffSouth(cx, cz) && worldZ - chunkMinZ < margin) return true;
        return false;
    }

    /// <summary>(cx,cz) 청크의 동/서/남/북 경계 각각이 절벽인지 — 이웃 청크와 단이 다르고
    /// 그 경계가 램프로 승격되지 않았으면 절벽이다(SampleHeight에서 보간이 적용되지 않는
    /// 경계와 동일한 조건).</summary>
    private bool IsCliffEast(int cx, int cz) =>
        cx + 1 < _chunksPerSide && _tier[cx, cz] != _tier[cx + 1, cz] && !_rampEast[cx, cz];

    private bool IsCliffWest(int cx, int cz) =>
        cx - 1 >= 0 && _tier[cx, cz] != _tier[cx - 1, cz] && !_rampEast[cx - 1, cz];

    private bool IsCliffNorth(int cx, int cz) =>
        cz + 1 < _chunksPerSide && _tier[cx, cz] != _tier[cx, cz + 1] && !_rampNorth[cx, cz];

    private bool IsCliffSouth(int cx, int cz) =>
        cz - 1 >= 0 && _tier[cx, cz] != _tier[cx, cz - 1] && !_rampNorth[cx, cz - 1];

    /// <summary>이 칸(격자 한 변 길이 step)의 실제 렌더링되는 두 삼각형
    /// (Ta=(p00,p11,p10), Tb=(p00,p01,p11) — ProceduralArena.BuildTerrain과 동일한 대각선
    /// 분할) 각각의 경사(수평/수직 비율)를 계산한다.</summary>
    public static (double SlopeA, double SlopeB) QuadTriangleSlopes(double h00, double h10, double h01, double h11, double step)
    {
        double slopeA = Math.Sqrt((h10 - h00) * (h10 - h00) + (h10 - h11) * (h10 - h11)) / step;
        double slopeB = Math.Sqrt((h01 - h11) * (h01 - h11) + (h01 - h00) * (h01 - h00)) / step;
        return (slopeA, slopeB);
    }

    private double TierHeight(int cx, int cz) => _tier[cx, cz] * _heightStep;

    private int ChunkIndex(double worldCoord) =>
        Math.Clamp((int)Math.Floor((worldCoord - _min) / _chunkSize), 0, _chunksPerSide - 1);

    /// <summary>두 청크 높이차를 MaxWalkableSlope 이하로 건너기 위해 필요한 편도 반경 —
    /// 여유 배율(RampSafetyMargin)을 곱해 실제 경사가 기준보다 확실히 완만하게 한다.</summary>
    private double RampHalfWidth(double h1, double h2)
    {
        double diff = Math.Abs(h2 - h1);
        double halfWidth = diff / (2.0 * _maxWalkableSlope) * RampSafetyMargin;
        return Math.Max(halfWidth, _chunkSize * 0.05);
    }

    /// <summary>각 청크 중심에 저주파 노이즈를 샘플링해 정수 "단"을 배정한다. 스폰 반경
    /// 안쪽은 항상 0단으로 고정해 시작 지점이 평평하게 한다.</summary>
    private void GenerateTiers(double noiseScale, int maxTierMagnitude, double safeZoneRadius)
    {
        for (int cz = 0; cz < _chunksPerSide; cz++)
        {
            for (int cx = 0; cx < _chunksPerSide; cx++)
            {
                double worldX = _min + (cx + 0.5) * _chunkSize;
                double worldZ = _min + (cz + 0.5) * _chunkSize;
                double n = Perlin(worldX / noiseScale, worldZ / noiseScale); // 대략 [-1, 1]
                _tier[cx, cz] = (int)Math.Round(n * maxTierMagnitude);

                if (Math.Sqrt(worldX * worldX + worldZ * worldZ) < safeZoneRadius)
                    _tier[cx, cz] = 0;
            }
        }
    }

    /// <summary>인접 청크끼리 단 차이가 maxJump를 넘으면 낮은 쪽으로 깎는 이완(erosion)
    /// 패스 — 그래야 어떤 절벽/램프든 항상 한 청크 폭 안에서 해결된다는 게 보장된다.
    /// 봉우리든 구덩이든 상관없이 대칭적으로 동작해서(양쪽 다 서로에 대해 검사) 극단값이
    /// 깎여 나간다. 작은 격자라 몇 패스 안에 수렴한다.</summary>
    private void RelaxAdjacentJumps(int maxJump)
    {
        for (int pass = 0; pass < MaxRelaxationPasses; pass++)
        {
            bool changed = false;
            for (int cz = 0; cz < _chunksPerSide; cz++)
            {
                for (int cx = 0; cx < _chunksPerSide; cx++)
                {
                    changed |= ClampAgainstNeighbor(cx, cz, cx + 1, cz, maxJump);
                    changed |= ClampAgainstNeighbor(cx, cz, cx - 1, cz, maxJump);
                    changed |= ClampAgainstNeighbor(cx, cz, cx, cz + 1, maxJump);
                    changed |= ClampAgainstNeighbor(cx, cz, cx, cz - 1, maxJump);
                }
            }
            if (!changed)
                break;
        }
    }

    private bool ClampAgainstNeighbor(int cx, int cz, int nx, int nz, int maxJump)
    {
        if (nx < 0 || nx >= _chunksPerSide || nz < 0 || nz >= _chunksPerSide)
            return false;
        if (_tier[cx, cz] - _tier[nx, nz] <= maxJump)
            return false;
        _tier[cx, cz] = _tier[nx, nz] + maxJump;
        return true;
    }

    /// <summary>청크 그래프 위에서 Kruskal MST. 같은 단끼리는 바로 이어붙이고, 다른 단끼리는
    /// 전부 "절벽 후보"로 놓은 뒤 단 차이가 작은 것부터 골라 스폰~모든 청크가 하나의
    /// 트리로 이어질 때까지만 램프로 승격한다. 격자는 4방향 인접만으로도 항상 완전히
    /// 연결되어 있으므로 이 한 번의 MST로 모든 청크가 스폰에서 도달 가능함이 보장된다 —
    /// 예전 설계처럼 "이 근사치로 충분히 연결됐을 것" 하고 여러 패스를 반복 검증할 필요가
    /// 없다(2026-08-13 이전 설계의 근본적 약점이었음).
    ///
    /// MST는 정의상 딱 필요한 최소 개수(componentCount - 1)만 램프로 승격하므로, 같은
    /// 단끼리 뭉친 평지 덩어리가 넓을수록 그 덩어리 전체가 램프 단 하나로만 나머지와
    /// 이어지는 경우가 많아 "갈색길이 너무 적다"는 피드백을 받았다(2026-08-13). 그래서
    /// MST 뒤에 보너스 패스를 하나 더 둔다 — 이미 연결됐어도(Find(a)==Find(b)) 비용이
    /// 가장 낮은(가장 완만한) 후보 몇 개를 componentCount에 비례한 예산만큼 추가로 램프
    /// 승격해서, 넓은 평지 덩어리 사이에 지름길이 하나 더 생기게 한다 — 연결성 자체는
    /// 이미 MST가 보장했으므로 이 보너스는 순수하게 "조금 더 다닐 수 있는 길"만 늘린다.</summary>
    private void BuildConnectivity()
    {
        int n = _chunksPerSide * _chunksPerSide;
        var parent = new int[n];
        for (int i = 0; i < n; i++)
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
        int Idx(int cx, int cz) => cz * _chunksPerSide + cx;
        (double X, double Z) Midpoint(int a, int b)
        {
            int aCx = a % _chunksPerSide, aCz = a / _chunksPerSide;
            int bCx = b % _chunksPerSide, bCz = b / _chunksPerSide;
            return ((aCx + bCx) / 2.0, (aCz + bCz) / 2.0);
        }
        void PromoteToRamp(int a, int b)
        {
            int aCx = a % _chunksPerSide, aCz = a / _chunksPerSide;
            int bCx = b % _chunksPerSide, bCz = b / _chunksPerSide;
            if (aCz == bCz)
                _rampEast[Math.Min(aCx, bCx), aCz] = true;
            else
                _rampNorth[aCx, Math.Min(aCz, bCz)] = true;
        }

        var candidates = new List<(int A, int B, int Cost)>();
        for (int cz = 0; cz < _chunksPerSide; cz++)
        {
            for (int cx = 0; cx < _chunksPerSide; cx++)
            {
                if (cx + 1 < _chunksPerSide)
                {
                    int diff = Math.Abs(_tier[cx, cz] - _tier[cx + 1, cz]);
                    if (diff == 0)
                        Union(Idx(cx, cz), Idx(cx + 1, cz));
                    else
                        candidates.Add((Idx(cx, cz), Idx(cx + 1, cz), diff));
                }
                if (cz + 1 < _chunksPerSide)
                {
                    int diff = Math.Abs(_tier[cx, cz] - _tier[cx, cz + 1]);
                    if (diff == 0)
                        Union(Idx(cx, cz), Idx(cx, cz + 1));
                    else
                        candidates.Add((Idx(cx, cz), Idx(cx, cz + 1), diff));
                }
            }
        }

        // 같은 단끼리 뭉친(=Union이 끝난) 평지 덩어리가 몇 개인지 — 보너스 램프 예산의
        // 기준. 이후 MST가 정확히 (componentCount - 1)개의 램프로 이 전부를 하나로
        // 잇는다.
        var roots = new HashSet<int>();
        for (int i = 0; i < n; i++)
            roots.Add(Find(i));
        int componentCount = roots.Count;

        // 같은 비용(MaxAdjacentTierJump 기본값이 1이면 사실상 전부 비용 1)끼리는 순서가
        // 격자 스캔 순서(raster order)에 고정되지 않도록 먼저 통째로 섞는다 — 안 그러면
        // MST와 보너스 패스 둘 다 "먼저 스캔되는 지역"에 램프가 몰리는 공간적 편향이
        // 생긴다("갈색길이 너무 몰려서 생긴다"는 피드백, 2026-08-13). 셔플 뒤 비용 기준
        // 안정 정렬(OrderBy)을 하면 비용 우선순위(더 완만한 경계 먼저)는 그대로 지키면서
        // 같은 비용끼리는 셔플된 순서가 유지돼 지도 전체에 고르게 흩어진다.
        for (int i = candidates.Count - 1; i > 0; i--)
        {
            int j = _rng.Next(i + 1);
            (candidates[i], candidates[j]) = (candidates[j], candidates[i]);
        }
        candidates = candidates.OrderBy(c => c.Cost).ToList();
        var usedByMst = new bool[candidates.Count];
        var promotedMidpoints = new List<(double X, double Z)>();
        for (int i = 0; i < candidates.Count; i++)
        {
            var (a, b, _) = candidates[i];
            if (Find(a) == Find(b))
                continue;
            Union(a, b);
            usedByMst[i] = true;
            PromoteToRamp(a, b);
            promotedMidpoints.Add(Midpoint(a, b));
        }

        // 보너스 램프끼리(그리고 MST가 이미 놓은 램프와도) 최소 간격을 강제한다 — 후보
        // 셔플만으로는 확률적으로만 흩어질 뿐 "몰려서 생긴다"는 피드백을 확실히 없애지
        // 못했다(실측: 평균 최근접 거리가 셔플 전 1.27칸 → 셔플 후 1.40칸로 소폭 개선에
        // 그침, 2026-08-13). 이미 놓인 램프에서 MinBonusRampSpacingChunks 안쪽인 후보는
        // 그냥 건너뛰어서, 예산이 남아도 같은 구역에 몰아 놓지 않는다.
        double minSpacing = Math.Max(2.0, _chunksPerSide * 0.15);
        int bonusBudget = (int)Math.Round(componentCount * _bonusRampRatio);
        int bonusUsed = 0;
        for (int i = 0; i < candidates.Count && bonusUsed < bonusBudget; i++)
        {
            if (usedByMst[i])
                continue;
            var (a, b, _) = candidates[i];
            var mid = Midpoint(a, b);
            bool tooClose = promotedMidpoints.Any(p =>
                (p.X - mid.X) * (p.X - mid.X) + (p.Z - mid.Z) * (p.Z - mid.Z) < minSpacing * minSpacing);
            if (tooClose)
                continue;

            PromoteToRamp(a, b);
            promotedMidpoints.Add(mid);
            bonusUsed++;
        }
    }

    private static double SmoothStep01(double t) => t * t * (3.0 - 2.0 * t);
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;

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

    private static double Grad(int hash, double x, double y)
    {
        int h = hash & 7;
        double u = h < 4 ? x : y;
        double v = h < 4 ? y : x;
        return ((h & 1) == 0 ? u : -u) + ((h & 2) == 0 ? v : -v);
    }
}
