using System;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 화면 우상단, 목표 문구(BattleObjectiveHud) 아래에 아직 쓰지 않은 스탯 제단, 아직 부수지 않은 상자, 아직 안 쓴
/// 회복의 샘이 맵에 몇 개 남았는지 "남은 수 / 처음 수"로 보여준다 — 맵에 미니맵이 없어 남은 개수를 알 길이 없어서
/// 만든 칸이다. 오브젝트 종류마다 그룹(Groups)에 들어 있어 그 멤버 중 아직 남은 것을 세고(CountedKind), 처음 수는
/// 전투에서 본 최댓값이다(배틀맵이 열릴 때 한꺼번에 생기므로 정확하다). 종류를 더하려면 Kinds에 한 줄을 넣으면 된다.
/// 맵에 하나도 없는 종류는 줄 자체를 그리지 않는다. 개수는 자주 안 바뀌어 PollIntervalSeconds마다만 다시 센다.
/// 전투 중(GameFlowState.Combat)에만 그린다.
/// </summary>
public partial class MapObjectCountHud : Control
{
    [Export] public float Margin = 16f;
    /// <summary>목표 문구 패널(BattleObjectiveHud) 아래로 이만큼 내려서 그린다.</summary>
    [Export] public float Top = 152f;
    [Export] public int FontSize = 18;
    [Export] public float LineGap = 4f;
    [Export] public float BackgroundPadding = 12f;
    [Export] public float PollIntervalSeconds = 0.25f;
    [Export] public Color BackgroundColor = new(0.04f, 0.04f, 0.06f, 0.72f);
    [Export] public Color LabelColor = new(1f, 1f, 1f, 0.9f);
    [Export] public Color StatAltarColor = new(0.45f, 0.78f, 1f, 1f);
    [Export] public Color ChestColor = new(0.95f, 0.78f, 0.2f, 1f);
    [Export] public Color SpringColor = new(0.35f, 0.9f, 0.85f, 1f);
    [Export] public Color EmptyColor = new(1f, 1f, 1f, 0.4f);

    /// <summary>세는 오브젝트 한 종류 — 표시 이름, 속한 그룹, 아직 남았는지 판정, 숫자 색, 지금까지 본 처음 수.</summary>
    private sealed class CountedKind
    {
        public CountedKind(string label, string group, Func<Node, bool> isRemaining, Color accent)
        {
            Label = label;
            Group = group;
            IsRemaining = isRemaining;
            Accent = accent;
        }

        public string Label { get; }
        public string Group { get; }
        public Func<Node, bool> IsRemaining { get; }
        public Color Accent { get; }
        public int Left { get; set; }
        public int Total { get; set; }
    }

    private GameManager _gameManager = null!;
    private CountedKind[] _kinds = Array.Empty<CountedKind>();
    private double _pollTimer;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _kinds = new[]
        {
            new CountedKind("스탯 제단", Groups.StatAltar, node => node is StatAltar { Used: false }, StatAltarColor),
            new CountedKind("보물 상자", Groups.TreasureChest, node => node is TreasureChest { Opened: false } && !node.IsQueuedForDeletion(), ChestColor),
            new CountedKind("회복의 샘", Groups.HealingSpring, node => node is HealingSpring { Used: false }, SpringColor),
        };
    }

    public override void _Process(double delta)
    {
        _pollTimer -= delta;
        if (_pollTimer > 0.0)
            return;
        _pollTimer = PollIntervalSeconds;

        if (_gameManager.CurrentState != GameFlowState.Combat)
        {
            if (ForgetCounts())
                QueueRedraw();
            return;
        }

        bool changed = false;
        foreach (var kind in _kinds)
        {
            int left = 0;
            foreach (Node node in GetTree().GetNodesInGroup(kind.Group))
                if (kind.IsRemaining(node))
                    left++;

            int total = Math.Max(kind.Total, left);
            changed |= left != kind.Left || total != kind.Total;
            kind.Left = left;
            kind.Total = total;
        }
        if (changed)
            QueueRedraw();
    }

    /// <summary>전투가 아닐 때 세어 둔 개수를 지운다 — 지운 게 있었으면 true.</summary>
    private bool ForgetCounts()
    {
        bool forgot = false;
        foreach (var kind in _kinds)
        {
            forgot |= kind.Total != 0 || kind.Left != 0;
            kind.Left = 0;
            kind.Total = 0;
        }
        return forgot;
    }

    public override void _Draw()
    {
        if (_gameManager.CurrentState != GameFlowState.Combat)
            return;

        var shown = Array.FindAll(_kinds, kind => kind.Total > 0);
        if (shown.Length == 0)
            return;

        Font font = ThemeDB.FallbackFont;
        float lineHeight = font.GetStringSize("가", HorizontalAlignment.Left, -1f, FontSize).Y;
        float contentWidth = 0f;
        foreach (var kind in shown)
            contentWidth = Mathf.Max(contentWidth, font.GetStringSize(LabelOf(kind) + CountOf(kind) + TotalOf(kind), HorizontalAlignment.Left, -1f, FontSize).X);

        float contentHeight = lineHeight * shown.Length + LineGap * (shown.Length - 1);
        float right = Size.X - Margin;
        DrawRect(new Rect2(
            right - contentWidth - BackgroundPadding, Top - BackgroundPadding,
            contentWidth + BackgroundPadding * 2f, contentHeight + BackgroundPadding * 2f), BackgroundColor, true);

        for (int i = 0; i < shown.Length; i++)
        {
            var kind = shown[i];
            string label = LabelOf(kind);
            string count = CountOf(kind);
            string total = TotalOf(kind);
            float labelWidth = font.GetStringSize(label, HorizontalAlignment.Left, -1f, FontSize).X;
            float countWidth = font.GetStringSize(count, HorizontalAlignment.Left, -1f, FontSize).X;
            float totalWidth = font.GetStringSize(total, HorizontalAlignment.Left, -1f, FontSize).X;
            float x = right - labelWidth - countWidth - totalWidth;
            float baseline = Top + i * (lineHeight + LineGap) + lineHeight;
            bool none = kind.Left == 0;

            DrawString(font, new Vector2(x, baseline), label, HorizontalAlignment.Left, -1f, FontSize, none ? EmptyColor : LabelColor);
            DrawString(font, new Vector2(x + labelWidth, baseline), count, HorizontalAlignment.Left, -1f, FontSize, none ? EmptyColor : kind.Accent);
            DrawString(font, new Vector2(x + labelWidth + countWidth, baseline), total, HorizontalAlignment.Left, -1f, FontSize, none ? EmptyColor : LabelColor);
        }
    }

    private static string LabelOf(CountedKind kind) => kind.Label + "  ";

    private static string CountOf(CountedKind kind) => kind.Left.ToString();

    private static string TotalOf(CountedKind kind) => "/" + kind.Total;
}
