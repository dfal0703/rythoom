using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 활성 버프들을 아이콘(네모 칸) + 지속시간 바로 한 줄에 나열해서 보여준다
/// (2026-08-14 사용자 요청: "버프들은 새로 생길 때마다 버프 슬롯에 하나씩 추가됨").
/// 산탄총 콤보 "산탄 강화"(shotgun_boost)가 첫 예시일 뿐 — 이 클래스는 특정 버프를
/// 전혀 모른다. PlayerCombat.ActiveBuffs(매 프레임 SkillCaster.BuffTracker에서
/// 뽑아옴)를 폴링해서 있는 만큼만 슬롯을 그리므로, 나중에 다른 무기/스킬이 또 다른
/// 버프를 발동시켜도(SkillCaster가 BuffTracker.Trigger만 호출하면) 이 파일은 손댈
/// 필요 없이 슬롯이 하나 더 늘어난다 — "버프가 여러 개 중첩되면 이 슬롯을 쓸
/// 예정" 요청이 이 범용성.
///
/// 아이콘 자체는 아직 텍스처가 없어 "네모 칸 + 문구(BuffDisplay.Label — 예: 산탄
/// 강화는 "S1"/"S2"/"S3", 산탄 난사는 "난사")"로 표현한다(PlaceholderSprite와 같은
/// 방침 — 아트가 정해지면 텍스트 대신 텍스처만 그리면 됨). 바는 버프가 발동한
/// 순간 꽉 찼다가 지속시간이 지날수록(BuffDisplay.
/// RemainingRatio) 왼쪽부터 줄어든다. 버프가 시간이 지나 스스로 만료될 수도
/// 있어서(신호 없이 조용히 목록에서 빠짐) RhythmRing/SheetMusicPanel과 같은
/// 방식으로 매 프레임 다시 그린다.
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
