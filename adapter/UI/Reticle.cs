using Godot;

namespace Rythoom.Adapter.UI;

/// <summary>화면 중앙 흰색 십자 조준선.</summary>
public partial class Reticle : Control
{
    [Export] public float ArmLength = 10f;
    [Export] public float Thickness = 2f;
    [Export] public float Gap = 4f;
    [Export] public Color Color = Colors.White;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Draw()
    {
        Vector2 center = Size / 2f;
        DrawLine(center - new Vector2(0, Gap + ArmLength), center - new Vector2(0, Gap), Color, Thickness);
        DrawLine(center + new Vector2(0, Gap), center + new Vector2(0, Gap + ArmLength), Color, Thickness);
        DrawLine(center - new Vector2(Gap + ArmLength, 0), center - new Vector2(Gap, 0), Color, Thickness);
        DrawLine(center + new Vector2(Gap, 0), center + new Vector2(Gap + ArmLength, 0), Color, Thickness);
    }
}
