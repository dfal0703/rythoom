using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 조준선을 감싸는 마름모형 리듬 판정 링 (제안서 목업의 "반투명한 리듬 UI").
/// 마커가 마름모 둘레(상->우->하->좌->상)를 한 비트에 한 바퀴씩 순환하고,
/// 상단 꼭짓점을 지나는 순간이 정박 — 그 타이밍에 클릭하면 Perfect에 가까워진다.
/// Conductor.GetBeatPhase()를 매 프레임 읽어 그리므로 별도 트윈/타이머가 필요 없다.
/// </summary>
public partial class RhythmRing : Control
{
    [Export] public float Radius = 46f;
    [Export] public float NodeRadius = 6f;
    [Export] public float MarkerRadius = 5f;
    [Export] public Color RingColor = new(1f, 1f, 1f, 0.35f);
    [Export] public Color MarkerColor = new(1f, 0.85f, 0.3f, 1f);

    private Conductor _conductor = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _conductor = GetNode<Conductor>("/root/Conductor");
    }

    public override void _Process(double delta)
    {
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 center = Size / 2f;
        Vector2[] corners =
        {
            center + new Vector2(0, -Radius),  // 상
            center + new Vector2(Radius, 0),   // 우
            center + new Vector2(0, Radius),   // 하
            center + new Vector2(-Radius, 0),  // 좌
        };

        for (int i = 0; i < corners.Length; i++)
            DrawLine(corners[i], corners[(i + 1) % corners.Length], RingColor, 2f);
        foreach (var corner in corners)
            DrawArc(corner, NodeRadius, 0f, Mathf.Tau, 24, RingColor, 2f);

        Vector2 markerPos = PositionOnPerimeter(corners, (float)_conductor.GetBeatPhase());
        DrawCircle(markerPos, MarkerRadius, MarkerColor);
    }

    private static Vector2 PositionOnPerimeter(Vector2[] corners, float phase)
    {
        float t4 = Mathf.PosMod(phase, 1f) * corners.Length;
        int index = Mathf.Clamp((int)t4, 0, corners.Length - 1);
        float t = t4 - index;
        return corners[index].Lerp(corners[(index + 1) % corners.Length], t);
    }
}
