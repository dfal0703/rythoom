using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 원소/무기 ID -> 임시 색상 매핑. 실제 아트가 들어오기 전까지 제단 받침/손 구체,
/// 투사체, 데미지 숫자 같은 placeholder 시각 요소를 구분하는 용도. 원소 4종(콤보
/// 스킬이 씀)과 무기 4종(평타/차지 공격이 씀)을 같은 표에 같이 둔다 — 둘 다 "임시
/// 색으로 구분되는 ID"라는 역할이 같아서다. 아트 확정되면 이 파일만 정리하면 됨.
/// </summary>
public static class ElementColor
{
    public static Color For(string? id) => id switch
    {
        "fire" => new Color(0.85f, 0.2f, 0.1f),
        "holy" => new Color(0.95f, 0.9f, 0.65f),
        "wind" => new Color(0.55f, 0.9f, 0.75f),
        "earth" => new Color(0.5f, 0.35f, 0.2f),
        "shotgun" => new Color(0.9f, 0.65f, 0.15f),
        "laser" => new Color(0.9f, 0.2f, 0.85f),
        "sniper" => new Color(0.2f, 0.55f, 0.95f),
        "melee" => new Color(0.75f, 0.75f, 0.8f),
        "thorns" => new Color(0.85f, 0.8f, 0.4f),
        "missile" => new Color(1f, 0.55f, 0.2f),
        _ => new Color(0.5f, 0.5f, 0.5f),
    };
}
