using System.Collections.Generic;
using Godot;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 화면 어디서든(로비/배틀맵 공통) 쓸 수 있는 스택형 알림(2026-08-18 사용자 요청:
/// "이제부터 notice 라는 개념 사용할거야. 퀘스트 완료 혹은 플레이어에게 알림이
/// 필요하면 사용하는 건데, 스택형으로 구성되어있어 ... 앞으로 자주 사용할거니 잘
/// 정리해둬"). PauseMenu와 같은 방식(project.godot에 씬 자체가 Autoload)으로 등록돼
/// 있어서 로비→배틀맵 전환에도 죽지 않고 화면 위에 계속 떠 있다.
///
/// 쓰는 법 — 어느 스크립트에서든:
/// <code>GetNode&lt;NoticeCenter&gt;("/root/NoticeCenter").Push("문구");</code>
/// 다른 Autoload(GameManager 등)와 완전히 같은 접근 방식이라 새로 익힐 게 없다.
/// 강조색을 주려면 두 번째 인자로 <see cref="QuestCompleteColor"/>/<see cref="WarningColor"/>
/// 중 하나(또는 아무 Color나)를 넘기면 된다 — 생략하면 무난한 <see cref="InfoColor"/>.
/// 지속시간도 세 번째 인자로 초 단위 override 가능(생략하면 DefaultDurationSeconds).
///
/// "스택형"(사용자 지정) — 알림마다 독립적인 만료 시각을 가지고 있어서, 여러 개가
/// 동시에 화면에 쌓여 보일 수 있다. 화면 상단 중앙에 먼저 뜬 게 위, 나중에 뜬 게
/// 아래로 쌓이고, 각자 자기 지속시간이 끝나면 사라지며 아래 알림들이 자동으로 한
/// 칸씩 올라온다(고정 슬롯이 아니라 살아있는 알림 목록을 매 프레임 다시 배치하는
/// 방식이라 별도 정렬/재배치 로직이 필요 없다).
///
/// 실제 사용 예(2026-08-18) — GameManager.RegisterNormalMonsterKill(퀘스트 완료)과
/// GameManager.ActivateLegion(재앙의 군단 소환) 참고. 앞으로 새 퀘스트/
/// 이벤트가 생기면 그 조건을 감지하는 자리에서 바로 Push를 부르면 된다 — GD.Print를
/// 아무데서나 부르는 것과 같은 감각으로 쓰도록 의도한 설계.
/// </summary>
public partial class NoticeCenter : CanvasLayer
{
    /// <summary>2026-08-18 재수정: "일시정지는 모든 시간의 흐름이 멈추어야 해"
    /// (리팩토링 지시 중 하나) — 예전엔 ExpiresAtMs(Time.GetTicksMsec() 기준 절대
    /// 만료 시각)였는데, 이 값은 일시정지와 무관하게 계속 흐르는 실제 벽시계라
    /// 일시정지 메뉴를 오래 띄워두면 그동안 알림이 눈에 안 보이는 채로 만료돼
    /// 버렸다(닫자마자 원래 남았어야 할 표시 시간 없이 바로 사라짐). RemainingSeconds로
    /// 바꿔서 _Process(delta)로 직접 깎는다 — NoticeCenter가 Pausable(기본값)이라
    /// 일시정지 중엔 _Process 자체가 안 불려 저절로 멈춘다.</summary>
    private readonly record struct Notice(string Text, Color AccentColor, double DurationSeconds, double RemainingSeconds);

    /// <summary>카테고리 구분 없이 쓰는 기본색 — 일반 정보성 알림.</summary>
    public static readonly Color InfoColor = new(0.85f, 0.85f, 0.9f, 1f);
    /// <summary>퀘스트/목표 달성류 — HUD의 노란 강조색(ObjectiveCountColor 등)과 통일.</summary>
    public static readonly Color QuestCompleteColor = new(1f, 0.85f, 0.25f, 1f);
    /// <summary>위험/경고성(재앙의 군단 소환 등) — 붉은 계열.</summary>
    public static readonly Color WarningColor = new(0.95f, 0.35f, 0.3f, 1f);

    /// <summary>2026-08-18 재수정: "게임에 집중하느라 잘 안보이니 더 강조시켜줘" —
    /// 4초는 전투 중 화면 하단/중앙에 시선이 쏠려 있으면 놓치기 쉬웠다. 박스
    /// 크기/글자 크기를 키우고 테두리 전체를 강조색으로 둘러서(예전엔 왼쪽
    /// 세로줄만) 눈에 더 잘 띄게 하는 김에 표시 시간도 같이 늘렸다.</summary>
    [Export] public double DefaultDurationSeconds = 5.5;
    [Export] public double FadeSeconds = 0.4;
    [Export] public float TopMargin = 24f;
    [Export] public float BoxWidth = 420f;
    [Export] public float BoxHeight = 56f;
    [Export] public float BoxGap = 10f;
    [Export] public float AccentBarWidth = 6f;
    /// <summary>왼쪽 세로줄과 별개로 박스 테두리 전체를 감싸는 강조선 두께 — 배경만
    /// 있을 때보다 윤곽이 또렷해져서 전투 중에도 알림이 있다는 걸 놓치기 어렵다.</summary>
    [Export] public float BorderWidth = 2f;
    [Export] public int FontSize = 19;
    [Export] public Color BoxBackgroundColor = new(0.04f, 0.04f, 0.06f, 0.92f);
    [Export] public Color TextColor = Colors.White;

    private readonly List<Notice> _notices = new();
    private Control _canvas = null!;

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
        _notices.Add(new Notice(text, accentColor ?? InfoColor, duration, duration));
        _canvas.QueueRedraw();
    }

    /// <summary>지금 떠 있는 알림을 전부 즉시 지운다 — 타이틀 화면 도달 시
    /// (TitleScreen._Ready, 2026-08-18 사용자 요청: "어떤 이유로든 타이틀 화면으로
    /// 돌아가면, 모든 타이머와 모든 값이 초기화 되어야 해") 호출해서, 죽거나 판을
    /// 나갈 때 마침 떠 있던 이전 판 알림이 타이틀 화면까지 넘어와 보이지 않게 한다.</summary>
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
        float x = (_canvas.Size.X - BoxWidth) / 2f;
        float y = TopMargin;
        Font font = ThemeDB.FallbackFont;

        foreach (var notice in _notices)
        {
            double remaining = notice.RemainingSeconds;
            double elapsed = notice.DurationSeconds - remaining;
            float alpha = ComputeAlpha(elapsed, remaining);

            var rect = new Rect2(new Vector2(x, y), new Vector2(BoxWidth, BoxHeight));
            _canvas.DrawRect(rect, BoxBackgroundColor with { A = BoxBackgroundColor.A * alpha }, true);
            _canvas.DrawRect(rect, notice.AccentColor with { A = alpha }, false, BorderWidth);
            _canvas.DrawRect(new Rect2(rect.Position, new Vector2(AccentBarWidth, BoxHeight)), notice.AccentColor with { A = alpha }, true);

            Vector2 textSize = font.GetStringSize(notice.Text, HorizontalAlignment.Left, -1f, FontSize);
            Vector2 textPos = new(
                rect.Position.X + AccentBarWidth + 12f,
                rect.Position.Y + (BoxHeight + textSize.Y * 0.7f) / 2f);
            _canvas.DrawString(font, textPos, notice.Text, HorizontalAlignment.Left, -1f, FontSize, TextColor with { A = alpha });

            y += BoxHeight + BoxGap;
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
