using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 활성 버프들을 아이콘(네모 칸) + 지속시간 바로 한 줄에 나열해서 보여준다 — 특정
/// 버프를 모르는 범용 컴포넌트로, PlayerCombat.ActiveBuffs를 폴링해 있는 만큼만
/// 슬롯을 그린다(새 버프가 추가돼도 이 파일은 손댈 필요 없음).
///
/// 아이콘은 텍스처 대신 문구(BuffDisplay.Label, 예: "S1"/"난사")로 표현한다
/// (PlaceholderSprite와 같은 방식). 바는 발동 순간 꽉 찼다가 BuffDisplay.
/// RemainingRatio를 따라 왼쪽부터 줄어든다. 버프가 신호 없이 조용히 만료될 수
/// 있어 매 프레임 다시 그린다.
/// </summary>
public partial class BuffBar : Control
{
    [Export] public float SlotSize = 36f;
    [Export] public float SlotGap = 8f;
    [Export] public float BarHeight = 5f;
    [Export] public float BarGap = 4f;
    [Export] public int TierFontSize = 16;
    [Export] public Color BorderColor = new(1f, 1f, 1f, 0.35f);
    [Export] public Color TierLabelColor = new(0.9f, 0.9f, 0.9f, 1f);
    [Export] public Color BarBackgroundColor = new(1f, 1f, 1f, 0.15f);
    [Export] public Color BarFillColor = new(0.55f, 0.95f, 0.6f, 1f);

    private PlayerCombat _combat = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _combat = GetNode<PlayerCombat>("%Combat");
    }

    public override void _Process(double delta)
    {
        QueueRedraw();
    }

    public override void _Draw()
    {
        IReadOnlyList<BuffDisplay> buffs = _combat.ActiveBuffs;
        for (int i = 0; i < buffs.Count; i++)
        {
            Vector2 origin = new(i * (SlotSize + SlotGap), 0);
            DrawBuffSlot(origin, buffs[i]);
        }
    }

    private void DrawBuffSlot(Vector2 origin, BuffDisplay buff)
    {
        var iconRect = new Rect2(origin, new Vector2(SlotSize, SlotSize));
        DrawRect(iconRect, BorderColor, false, 1.5f);

        string label = buff.Label;
        Font font = ThemeDB.FallbackFont;
        Vector2 textSize = font.GetStringSize(label, HorizontalAlignment.Left, -1f, TierFontSize);
        Vector2 textPos = origin + new Vector2(
            (SlotSize - textSize.X) / 2f,
            (SlotSize + textSize.Y * 0.7f) / 2f);
        DrawString(font, textPos, label, HorizontalAlignment.Left, -1f, TierFontSize, TierLabelColor);

        Vector2 barOrigin = origin + new Vector2(0, SlotSize + BarGap);
        DrawRect(new Rect2(barOrigin, new Vector2(SlotSize, BarHeight)), BarBackgroundColor, true);

        float filledWidth = SlotSize * (float)buff.RemainingRatio;
        if (filledWidth > 0f)
            DrawRect(new Rect2(barOrigin, new Vector2(filledWidth, BarHeight)), BarFillColor, true);
    }
}
