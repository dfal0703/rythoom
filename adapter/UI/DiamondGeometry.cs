using Godot;

namespace Rythoom.Adapter.UI;

/// <summary>RhythmRing과 SheetMusicPanel이 공유하는 마름모 좌표 계산 — 꼭짓점
/// 4개(상/우/하/좌 = 정박 0/1/2/3)와 그 사이 변 중점(엇박 .5) 위치.</summary>
public static class DiamondGeometry
{
    public static Vector2[] BuildCorners(Vector2 center, float radius) => new[]
    {
        center + new Vector2(0, -radius),
        center + new Vector2(radius, 0),
        center + new Vector2(0, radius),
        center + new Vector2(-radius, 0),
    };

    public static Vector2 EdgeMidpoint(Vector2[] corners, int cornerIndex) =>
        corners[cornerIndex].Lerp(corners[(cornerIndex + 1) % corners.Length], 0.5f);
}
