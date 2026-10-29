using Godot;
using Rythoom.Core;

namespace Rythoom.Adapter.UI;

/// <summary>희귀도(Rarity)별 표시 색 — 선택지 카드의 테두리/태그와 아이템 칸 테두리가 같이 쓴다.</summary>
public static class RarityColors
{
    public static Color For(Rarity rarity) => rarity switch
    {
        Rarity.Common => new Color(0.82f, 0.82f, 0.85f, 1f),
        Rarity.Rare => new Color(0.35f, 0.65f, 1f, 1f),
        Rarity.Epic => new Color(0.72f, 0.42f, 1f, 1f),
        Rarity.Legendary => new Color(1f, 0.7f, 0.2f, 1f),
        _ => Colors.White,
    };
}
