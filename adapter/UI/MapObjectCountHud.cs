using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 화면 우상단, 목표 문구(BattleObjectiveHud) 아래에 아직 쓰지 않은 스탯 제단과 아직 부수지 않은 상자가
/// 맵에 몇 개 남았는지 "남은 수 / 처음 수"로 보여준다 — 맵에 미니맵이 없어 남은 개수를 알 길이 없어서
/// 만든 칸이다. 오브젝트마다 그룹(stat_altar, treasure_chest)에 들어 있어 그 멤버를 세고, 처음 수는
/// 전투에서 본 최댓값이다(둘 다 배틀맵이 열릴 때 한꺼번에 생기므로 정확하다). 새 판이 시작되면(전투 시간이
/// 되감기면) 처음 수도 다시 센다. 개수는 자주 안 바뀌어 PollIntervalSeconds마다만 다시 센다. 전투 중(GameFlowState.Combat)에만 그린다.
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
    [Export] public Color EmptyColor = new(1f, 1f, 1f, 0.4f);

    private GameManager _gameManager = null!;
    private double _pollTimer;
    private double _lastBattleElapsed;
    private int _statAltarsLeft;
    private int _statAltarsTotal;
    private int _chestsLeft;
    private int _chestsTotal;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
    }

    public override void _Process(double delta)
    {
        _pollTimer -= delta;
        if (_pollTimer > 0.0)
            return;
        _pollTimer = PollIntervalSeconds;

        double elapsed = _gameManager.BattleElapsedSeconds;
        bool newRun = elapsed < _lastBattleElapsed;
        _lastBattleElapsed = elapsed;
        if (_gameManager.CurrentState != GameFlowState.Combat || newRun)
        {
            _statAltarsTotal = 0;
            _chestsTotal = 0;
            if (!newRun)
                return;
        }

        int statAltars = 0;
        foreach (Node node in GetTree().GetNodesInGroup("stat_altar"))
            if (node is StatAltar { Used: false })
                statAltars++;

        int chests = 0;
        foreach (Node node in GetTree().GetNodesInGroup("treasure_chest"))
            if (node is TreasureChest { Opened: false } && !node.IsQueuedForDeletion())
                chests++;

        if (statAltars == _statAltarsLeft && chests == _chestsLeft)
        {
            _statAltarsTotal = Mathf.Max(_statAltarsTotal, statAltars);
            _chestsTotal = Mathf.Max(_chestsTotal, chests);
            return;
        }

        _statAltarsLeft = statAltars;
        _chestsLeft = chests;
        _statAltarsTotal = Mathf.Max(_statAltarsTotal, statAltars);
        _chestsTotal = Mathf.Max(_chestsTotal, chests);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_gameManager.CurrentState != GameFlowState.Combat)
            return;
        if (_statAltarsTotal == 0 && _chestsTotal == 0)
            return;

        Font font = ThemeDB.FallbackFont;
        string[] labels = { "스탯 제단  ", "보물 상자  " };
        string[] counts =
        {
            $"{_statAltarsLeft}",
            $"{_chestsLeft}",
        };
        string[] totals =
        {
            $"/{_statAltarsTotal}",
            $"/{_chestsTotal}",
        };
        Color[] accents = { StatAltarColor, ChestColor };
        int[] lefts = { _statAltarsLeft, _chestsLeft };

        float lineHeight = font.GetStringSize("가", HorizontalAlignment.Left, -1f, FontSize).Y;
        float contentWidth = 0f;
        for (int i = 0; i < labels.Length; i++)
        {
            float width = font.GetStringSize(labels[i] + counts[i] + totals[i], HorizontalAlignment.Left, -1f, FontSize).X;
            contentWidth = Mathf.Max(contentWidth, width);
        }

        float contentHeight = lineHeight * labels.Length + LineGap * (labels.Length - 1);
        float right = Size.X - Margin;
        var background = new Rect2(
            right - contentWidth - BackgroundPadding, Top - BackgroundPadding,
            contentWidth + BackgroundPadding * 2f, contentHeight + BackgroundPadding * 2f);
        DrawRect(background, BackgroundColor, true);

        for (int i = 0; i < labels.Length; i++)
        {
            float labelWidth = font.GetStringSize(labels[i], HorizontalAlignment.Left, -1f, FontSize).X;
            float countWidth = font.GetStringSize(counts[i], HorizontalAlignment.Left, -1f, FontSize).X;
            float totalWidth = font.GetStringSize(totals[i], HorizontalAlignment.Left, -1f, FontSize).X;
            float x = right - labelWidth - countWidth - totalWidth;
            float baseline = Top + i * (lineHeight + LineGap) + lineHeight;
            bool none = lefts[i] == 0;

            DrawString(font, new Vector2(x, baseline), labels[i], HorizontalAlignment.Left, -1f, FontSize, none ? EmptyColor : LabelColor);
            DrawString(font, new Vector2(x + labelWidth, baseline), counts[i], HorizontalAlignment.Left, -1f, FontSize, none ? EmptyColor : accents[i]);
            DrawString(font, new Vector2(x + labelWidth + countWidth, baseline), totals[i], HorizontalAlignment.Left, -1f, FontSize, none ? EmptyColor : LabelColor);
        }
    }
}
