using System.Collections.Generic;
using Godot;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 화면 어디서든(로비/배틀맵 공통) 쓸 수 있는 스택형 알림 — PauseMenu와 같은 방식으로
/// Autoload 등록되어 있어서 로비→배틀맵 전환에도 유지된다.
///
/// 게임의 중요한 사건을 알리는 곳이다 — 재앙의 군단 소환, 목표 달성, 부활, 드문 몬스터의 등장처럼 플레이어가 놓치면
/// 안 되는 일. 플레이어가 직접 고른 결과(아이템·스탯·스킬 선택), 화면에 이미 드러나는 변화(체력 회복, 독, 시간 정지처럼
/// 전용 연출이 있는 것), 매번 반복되는 일은 띄우지 않는다. 알림이 많아질수록 정말 중요한 알림이 묻힌다.
///
/// 쓰는 법 — 어느 스크립트에서든:
/// <code>NoticeCenter.Of(this).Push("문구");</code>
/// 강조색은 두 번째 인자로 <see cref="QuestCompleteColor"/>/<see cref="WarningColor"/>
/// 중 하나(또는 아무 Color나), 생략하면 <see cref="InfoColor"/>. 지속시간도 세 번째
/// 인자로 초 단위 override 가능(생략하면 DefaultDurationSeconds).
///
/// 알림마다 독립적인 만료 시각을 가져서 여러 개가 동시에 쌓여 보일 수 있다. 화면
/// 상단 중앙에 먼저 뜬 게 위, 나중에 뜬 게 아래로 쌓이고 각자 지속시간이 끝나면
/// 사라지며 아래 알림들이 자동으로 한 칸씩 올라온다. 문구가 길면 상자가 MaxBoxWidth까지 넓어지고, 그래도 넘치면
/// 여러 줄로 접혀 상자가 세로로 커진다 — 글자가 상자 밖으로 나가는 일은 없다. 동시에 MaxStackedNotices개를 넘으면
/// 가장 오래된 알림부터 밀려난다.
///
/// 퀘스트 완료/이벤트 알림은 그 조건을 감지하는 자리에서 Push를 부르면 된다
/// (GameManager.RegisterNormalMonsterKill/ActivateLegion 참고).
/// </summary>
public partial class NoticeCenter : CanvasLayer
{
    private const string AutoloadPath = "/root/NoticeCenter";

    /// <summary>RemainingSeconds를 _Process(delta)로 직접 깎는 방식 — NoticeCenter가
    /// Pausable(기본값)이라 일시정지 중엔 _Process가 안 불려 만료도 저절로 멈춘다. 글자 배치(줄바꿈)와 상자 크기는
    /// 알림을 쌓을 때 한 번만 계산해 매 프레임 다시 재지 않는다.</summary>
    private readonly record struct Notice(
        Color AccentColor, double DurationSeconds, double RemainingSeconds,
        TextParagraph Text, Vector2 BoxSize, float TextHeight);

    /// <summary>카테고리 구분 없이 쓰는 기본색 — 일반 정보성 알림.</summary>
    public static readonly Color InfoColor = new(0.85f, 0.85f, 0.9f, 1f);
    /// <summary>퀘스트/목표 달성류 — HUD의 노란 강조색(ObjectiveCountColor 등)과 통일.</summary>
    public static readonly Color QuestCompleteColor = new(1f, 0.85f, 0.25f, 1f);
    /// <summary>위험/경고성(재앙의 군단 소환 등) — 붉은 계열.</summary>
    public static readonly Color WarningColor = new(0.95f, 0.35f, 0.3f, 1f);

    [Export] public double DefaultDurationSeconds = 5.5;
    [Export] public double FadeSeconds = 0.4;
    [Export] public float TopMargin = 24f;
    /// <summary>상자의 최소 너비 — 짧은 문구도 이 너비는 유지해 알림끼리 줄이 맞는다.</summary>
    [Export] public float BoxWidth = 420f;
    /// <summary>상자가 문구에 맞춰 넓어질 수 있는 최대 너비 — 이보다 길면 줄을 바꾼다. 화면이 이보다 좁으면 화면 너비에서
    /// ScreenSideMargin씩을 뺀 너비가 상한이다.</summary>
    [Export] public float MaxBoxWidth = 720f;
    [Export] public float ScreenSideMargin = 24f;
    /// <summary>한 줄짜리 알림의 상자 높이(최소 높이).</summary>
    [Export] public float BoxHeight = 56f;
    [Export] public float BoxGap = 10f;
    [Export] public float AccentBarWidth = 6f;
    /// <summary>왼쪽 세로줄(AccentBarWidth)과 별개로 박스 테두리 전체를 감싸는 강조선
    /// 두께 — 배경만 있을 때보다 윤곽을 또렷하게 한다.</summary>
    [Export] public float BorderWidth = 2f;
    [Export] public float TextPaddingX = 14f;
    [Export] public float TextPaddingY = 12f;
    [Export] public int FontSize = 19;
    [Export] public int MaxStackedNotices = 5;
    [Export] public Color BoxBackgroundColor = new(0.04f, 0.04f, 0.06f, 0.92f);
    [Export] public Color TextColor = Colors.White;

    private readonly List<Notice> _notices = new();
    private Control _canvas = null!;

    /// <summary>어느 노드에서든 알림 센터(Autoload)를 얻는다.</summary>
    public static NoticeCenter Of(Node context) => context.GetNode<NoticeCenter>(AutoloadPath);

    public override void _Ready()
    {
        _canvas = GetNode<Control>("%Canvas");
        _canvas.Draw += OnCanvasDraw;
    }

    /// <summary>알림을 스택에 새로 추가한다. accentColor를 생략하면 InfoColor,
    /// durationSeconds를 생략하면 DefaultDurationSeconds.</summary>
    public void Push(string text, Color? accentColor = null, double? durationSeconds = null)
    {
        double duration = durationSeconds ?? DefaultDurationSeconds;
        var (paragraph, boxSize, textHeight) = Layout(text);
        _notices.Add(new Notice(accentColor ?? InfoColor, duration, duration, paragraph, boxSize, textHeight));
        if (_notices.Count > MaxStackedNotices)
            _notices.RemoveRange(0, _notices.Count - MaxStackedNotices);
        _canvas.QueueRedraw();
    }

    /// <summary>문구를 상자에 맞게 배치한다 — 한 줄에 들어가면 그 길이에 맞춰 상자를 넓히고(BoxWidth ~ 상한), 상한을
    /// 넘으면 상한 너비에서 줄을 바꿔 상자를 세로로 키운다.</summary>
    private (TextParagraph Paragraph, Vector2 BoxSize, float TextHeight) Layout(string text)
    {
        Font font = ThemeDB.FallbackFont;
        float screenWidth = GetViewport().GetVisibleRect().Size.X;
        float maxBoxWidth = Mathf.Max(BoxWidth, Mathf.Min(MaxBoxWidth, screenWidth - ScreenSideMargin * 2f));
        float chrome = AccentBarWidth + TextPaddingX * 2f;

        float naturalWidth = font.GetStringSize(text, HorizontalAlignment.Left, -1f, FontSize).X;
        float boxWidth = Mathf.Clamp(naturalWidth + chrome + 2f, BoxWidth, maxBoxWidth);

        var paragraph = new TextParagraph
        {
            Width = boxWidth - chrome,
            Alignment = HorizontalAlignment.Left,
            BreakFlags = TextServer.LineBreakFlag.Mandatory | TextServer.LineBreakFlag.WordBound | TextServer.LineBreakFlag.Adaptive,
        };
        paragraph.AddString(text, font, FontSize);

        float textHeight = paragraph.GetSize().Y;
        float boxHeight = Mathf.Max(BoxHeight, textHeight + TextPaddingY * 2f);
        return (paragraph, new Vector2(boxWidth, boxHeight), textHeight);
    }

    /// <summary>지금 떠 있는 알림을 전부 즉시 지운다 — 타이틀 화면 도달 시(TitleScreen._Ready)
    /// 호출해서 이전 판 알림이 타이틀까지 넘어와 보이지 않게 한다.</summary>
    public void ClearAll()
    {
        _notices.Clear();
        _canvas.QueueRedraw();
    }

    public override void _Process(double delta)
    {
        if (_notices.Count == 0)
            return;

        for (int i = 0; i < _notices.Count; i++)
            _notices[i] = _notices[i] with { RemainingSeconds = _notices[i].RemainingSeconds - delta };

        _notices.RemoveAll(n => n.RemainingSeconds <= 0.0);
        _canvas.QueueRedraw();
    }

    private void OnCanvasDraw()
    {
        float y = TopMargin;

        foreach (var notice in _notices)
        {
            double remaining = notice.RemainingSeconds;
            double elapsed = notice.DurationSeconds - remaining;
            float alpha = ComputeAlpha(elapsed, remaining);

            var rect = new Rect2(new Vector2((_canvas.Size.X - notice.BoxSize.X) / 2f, y), notice.BoxSize);
            _canvas.DrawRect(rect, BoxBackgroundColor with { A = BoxBackgroundColor.A * alpha }, true);
            _canvas.DrawRect(rect, notice.AccentColor with { A = alpha }, false, BorderWidth);
            _canvas.DrawRect(new Rect2(rect.Position, new Vector2(AccentBarWidth, rect.Size.Y)), notice.AccentColor with { A = alpha }, true);

            var textPos = new Vector2(
                rect.Position.X + AccentBarWidth + TextPaddingX,
                rect.Position.Y + (rect.Size.Y - notice.TextHeight) / 2f);
            notice.Text.Draw(_canvas.GetCanvasItem(), textPos, TextColor with { A = alpha });

            y += rect.Size.Y + BoxGap;
        }
    }

    /// <summary>등장/퇴장 둘 다 FadeSeconds에 걸쳐 부드럽게 — elapsed/remaining 중
    /// 더 작은 쪽(둘 다 FadeSeconds로 정규화)이 기준이라, 지속시간이 FadeSeconds*2보다
    /// 짧아도 이상하게 겹쳐 깨지지 않는다.</summary>
    private float ComputeAlpha(double elapsed, double remaining)
    {
        float fadeIn = (float)Mathf.Clamp(elapsed / FadeSeconds, 0.0, 1.0);
        float fadeOut = (float)Mathf.Clamp(remaining / FadeSeconds, 0.0, 1.0);
        return Mathf.Min(fadeIn, fadeOut);
    }
}
