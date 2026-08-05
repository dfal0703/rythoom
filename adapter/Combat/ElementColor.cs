using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 원소 ID -> 임시 색상 매핑. 실제 HD2D 아트가 들어오기 전까지 제단 받침/손 구체 같은
/// placeholder 시각 요소를 원소별로 구분하는 용도. 아트 확정되면 이 파일만 정리하면 됨.
/// </summary>
public static class ElementColor
{
    public static Color For(string? elementId) => elementId switch
    {
        "fire" => new Color(0.85f, 0.2f, 0.1f),
        "holy" => new Color(0.95f, 0.9f, 0.65f),
        "wind" => new Color(0.55f, 0.9f, 0.75f),
        "earth" => new Color(0.5f, 0.35f, 0.2f),
        "electric" => new Color(0.95f, 0.9f, 0.2f),
        _ => new Color(0.5f, 0.5f, 0.5f),
    };
}
