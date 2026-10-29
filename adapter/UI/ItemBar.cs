using System;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Player;
using Rythoom.Core.Items;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 얻은 아이템을 한 줄 아이콘으로 보여준다 — 아이템마다 색 네모 칸 안에 한 글자 기호(ItemDescriptions.
/// GlyphOf)와 오른쪽 아래에 중첩 단계(×n)를 그린다. 아이템은 상자를 열 때만 바뀌므로 HealthBar처럼
/// GameManager.ItemsChanged에만 반응해 다시 그린다. 각 아이템의 효과는 F1 스킬 가이드에서 읽는다.
/// 칸 테두리는 아이템의 희귀도 색이고, 쿨타임으로 저절로 발동하는 아이템(ItemEffects.CooldownSecondsOf — 시간 정지·유도 미사일)은 칸 아래에 쿨타임이
/// 찬 비율을 가는 막대로 보여준다(그래서 이 아이템을 가졌을 때만 매 프레임 다시 그린다). 전투 중
/// (GameFlowState.Combat)에만 그린다.
/// </summary>
public partial class ItemBar : Control
{
    [Export] public float SlotSize = 34f;
    [Export] public float SlotGap = 6f;
    [Export] public int GlyphFontSize = 18;
    [Export] public int CountFontSize = 12;
    /// <summary>한 글자 기호의 기준선 높이(칸 위쪽에서부터, px).</summary>
    [Export] public float GlyphBaselineY = 19f;
    [Export] public float CooldownBarHeight = 3f;
    [Export] public Color CooldownBarColor = new(1f, 1f, 1f, 0.85f);

    private GameManager _gameManager = null!;
    private ItemAbilityRunner? _runner;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.ItemsChanged += QueueRedraw;
        QueueRedraw();
    }

    public override void _ExitTree()
    {
        _gameManager.ItemsChanged -= QueueRedraw;
    }

    /// <summary>아이템 아이콘 칸의 배경색.</summary>
    private static Color ColorOf(ItemKind item) => item switch
    {
        ItemKind.Poison => new Color(0.25f, 0.5f, 0.2f, 0.9f),
        ItemKind.Lifesteal => new Color(0.6f, 0.15f, 0.2f, 0.9f),
        ItemKind.Knockback => new Color(0.65f, 0.4f, 0.12f, 0.9f),
        ItemKind.Shield => new Color(0.2f, 0.4f, 0.65f, 0.9f),
        ItemKind.Execute => new Color(0.4f, 0.22f, 0.6f, 0.9f),
        ItemKind.Thorns => new Color(0.5f, 0.45f, 0.18f, 0.9f),
        ItemKind.Revive => new Color(0.75f, 0.6f, 0.15f, 0.9f),
        ItemKind.Slow => new Color(0.2f, 0.55f, 0.6f, 0.9f),
        ItemKind.TimeStop => new Color(0.25f, 0.4f, 0.8f, 0.9f),
        ItemKind.Missile => new Color(0.75f, 0.32f, 0.18f, 0.9f),
        ItemKind.HitSpeed => new Color(0.25f, 0.6f, 0.3f, 0.9f),
        ItemKind.HitInvulnerability => new Color(0.5f, 0.5f, 0.62f, 0.9f),
        ItemKind.Discernment => new Color(0.45f, 0.35f, 0.65f, 0.9f),
        ItemKind.ShotgunBulletSpeed => new Color(0.7f, 0.55f, 0.15f, 0.9f),
        ItemKind.ShotgunMagazine => new Color(0.45f, 0.45f, 0.5f, 0.9f),
        ItemKind.ShotgunPellets => new Color(0.75f, 0.4f, 0.1f, 0.9f),
        ItemKind.ShotgunSpread => new Color(0.3f, 0.5f, 0.6f, 0.9f),
        ItemKind.ShotgunReloadSpeed => new Color(0.4f, 0.55f, 0.25f, 0.9f),
        _ => new Color(0.3f, 0.3f, 0.3f, 0.9f),
    };

    public override void _Process(double delta)
    {
        if (_gameManager.CurrentState != GameFlowState.Combat)
            return;

        foreach (var item in _gameManager.Progression.Items.Owned())
        {
            if (ItemEffects.CooldownSecondsOf(item) is null)
                continue;
            QueueRedraw();
            return;
        }
    }

    public override void _Draw()
    {
        if (_gameManager.CurrentState != GameFlowState.Combat)
            return;

        Font font = ThemeDB.FallbackFont;
        var items = _gameManager.Progression.Items;
        int slot = 0;
        foreach (var item in items.Owned())
        {
            var rect = new Rect2(slot * (SlotSize + SlotGap), 0f, SlotSize, SlotSize);
            DrawRect(rect, ColorOf(item), true);
            DrawRect(rect, RarityColors.For(ItemEffects.RarityOf(item)), false, 1.75f);

            if (ItemEffects.CooldownSecondsOf(item) is not null)
            {
                _runner ??= GetTree().GetFirstNodeInGroup(Groups.ItemAbilityRunner) as ItemAbilityRunner;
                double ratio = _runner?.CooldownRatio(item) ?? 0.0;
                DrawRect(new Rect2(rect.Position.X, rect.End.Y + 2f, SlotSize, CooldownBarHeight), new Color(0f, 0f, 0f, 0.55f), true);
                DrawRect(new Rect2(rect.Position.X, rect.End.Y + 2f, SlotSize * (float)ratio, CooldownBarHeight), CooldownBarColor, true);
            }

            string glyph = ItemDescriptions.GlyphOf(item);
            Vector2 glyphSize = font.GetStringSize(glyph, HorizontalAlignment.Left, -1f, GlyphFontSize);
            // 글자는 칸의 위쪽 절반에 두고, 단계 숫자가 아래쪽 모서리에 들어가게 한다.
            DrawString(font, new Vector2(rect.Position.X + (SlotSize - glyphSize.X) / 2f, rect.Position.Y + GlyphBaselineY),
                glyph, HorizontalAlignment.Left, -1f, GlyphFontSize, Colors.White);

            int level = items.LevelOf(item);
            string count = level >= ItemEffects.MaxLevel ? "MAX" : $"×{level}";
            Vector2 countSize = font.GetStringSize(count, HorizontalAlignment.Left, -1f, CountFontSize);
            DrawString(font, new Vector2(rect.End.X - countSize.X - 2f, rect.End.Y - 2f),
                count, HorizontalAlignment.Left, -1f, CountFontSize, new Color(1f, 0.95f, 0.6f, 1f));
            slot++;
        }
    }
}
