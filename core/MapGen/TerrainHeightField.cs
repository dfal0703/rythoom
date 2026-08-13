using System;

namespace Rythoom.Core.MapGen;

/// <summary>
/// 순수 C# 2D Perlin 노이즈 기반 지형 높이 필드(megabonk류 언덕/고저차 참고). Core
/// 계층이라 Godot의 FastNoiseLite 대신 직접 구현했다 — Adapter(ProceduralArena)가
/// 이 연속 함수로 메쉬/콜리전을 굽고, ArenaPathGrid는 경사(Slope)로 절벽을 걸러내고,
/// EnemySpawner는 스폰 위치의 지면 높이를 여기서 얻는다. 플레이어 스폰 지점(월드
/// 원점)에서 SafeZoneRadius까지는 높이를 0으로 서서히 블렌딩해서, 시작하자마자
/// 경사면에 서 있는 일이 없게 한다.
///
/// 둥근 언덕보다 각진 느낌을 원해서(2026-08-12 피드백) 두 가지를 더한다:
/// 1) **테라스(계단화)** — 연속 높이를 TerraceStep 간격으로 반올림해서, 부드러운
///    곡면 대신 평평한 단(段)과 그 사이의 급격한 턱으로 이루어진 지형을 만든다.
/// 2) **평지 지역 마스크** — 훨씬 넓은 스케일(FlatRegionNoiseScale)의 노이즈로 지도를
///    "언덕 지역"과 "평지 지역"으로 나눠서, 언덕이 지도 전체에 고르게 깔리는 대신
///    완전히 평평한 구간도 섞여서 나오게 한다.
/// </summary>
public sealed class TerrainHeightField
{
    private const int Octaves = 4;
    private const double Persistence = 0.5;
    private const double Lacunarity = 2.0;
    /// <summary>평지/언덕 지역 마스크가 전환되는 폭(정규화 노이즈 값 기준) — 너무 좁으면
    /// 경계가 수직 절벽이 되고, 너무 넓으면 마스크 효과가 흐려져서 평지가 안 생긴다.</summary>
    private const double FlatRegionTransitionWidth = 0.08;

    private readonly int[] _perm = new int[512];
    private readonly double _noiseScale;
    private readonly double _maxHeight;
    private readonly double _safeZoneRadius;
    private readonly double _safeZoneBlend;
    private readonly double _terraceStep;
    private readonly double _flatRegionNoiseScale;
    private readonly double _flatRegionThreshold;

    public TerrainHeightField(int seed, double noiseScale, double maxHeight, double safeZoneRadius, double safeZoneBlend,
        double terraceStep, double flatRegionNoiseScale, double flatRegionThreshold)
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
    }

    /// <summary>월드 좌표(x,z)의 지형 높이(y). fBm(옥타브 합산 Perlin 노이즈)로 기본 높이를
    /// 구하고, 넓은 스케일의 마스크로 일부 지역을 평지로 누른 뒤, 그 결과를 계단 형태로
    /// 반올림해서 각진 단(段) 지형을 만든다. 스폰 안전지대 안쪽은 항상 0으로 블렌딩한다.</summary>
    public double SampleHeight(double worldX, double worldZ)
    {
        double height = SampleHillHeight(worldX, worldZ) * FlatRegionMask(worldX, worldZ);

        if (_terraceStep > 0.001)
            height = Math.Round(height / _terraceStep) * _terraceStep;

        double distFromSpawn = Math.Sqrt(worldX * worldX + worldZ * worldZ);
        double flatten = SmoothStep(_safeZoneRadius, _safeZoneRadius + _safeZoneBlend, distFromSpawn);
        return height * flatten;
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

    /// <summary>두 점 사이의 경사(수평 거리당 높이 차, 라디안 아님 — 비율). 절벽 판정
    /// (ArenaPathGrid가 못 오르는 급경사를 걷지-못함으로 표시)에 쓴다.</summary>
    public double Slope(double x1, double z1, double x2, double z2)
    {
        double horizontalDist = Math.Sqrt((x2 - x1) * (x2 - x1) + (z2 - z1) * (z2 - z1));
        if (horizontalDist < 1e-6)
            return 0.0;

        double h1 = SampleHeight(x1, z1);
        double h2 = SampleHeight(x2, z2);
        return Math.Abs(h2 - h1) / horizontalDist;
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
