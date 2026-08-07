using Godot;

namespace Rythoom.Adapter.UI;

/// <summary>
/// TimingGrade 문자열("Perfect"/"Good"/"Miss") -> 판정 UI 색상 매핑.
/// ElementColor.cs와 같은 목적의 placeholder 색상표.
/// </summary>
public static class JudgmentColor
{
    public static Color For(string grade) => grade switch
    {
        "Perfect" => new Color(0.35f, 0.95f, 0.45f),
        "Good" => new Color(0.95f, 0.85f, 0.25f),
        _ => new Color(0.95f, 0.25f, 0.25f), // Miss
    };
}
