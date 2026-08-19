using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 화면 우상단 — 재앙의 군단 소환까지 남은 시간과 그 바로 아래 현재 목표 문구를
/// 함께 보여준다.
///
/// 2026-08-18 재수정: "시간은 이렇게 바꾸자. 재앙의 군단 소환까지 - 03:00 에서
/// 타이머가 줄어드는거지" — 원래 배틀 경과 시간을 올려 세던 스톱워치를 걷어내고,
/// GameManager가 관리하는 03:00 카운트다운(LegionRemainingSeconds)을 그대로
/// 표시만 한다. 실제로 언제 재앙의 군단이 스폰되기 시작하는지(EnemySpawner가
/// 언제 활성화되는지)도 같은 GameManager 값(LegionActive)을 기준으로 하므로,
/// 화면에 보이는 숫자와 실제 발동 시점이 절대 어긋나지 않는다 — 이 Control은
/// 순수하게 표시만 하고 시간을 직접 재지 않는다.
///
/// "일반 몬스터 처치" 목표가 달성되면 GameManager가 그 자리에서 바로 NoticeCenter로
/// 알림을 띄우는데(2026-08-18, "notice라는 개념 사용할거야 ... 모든 퀘스트들도 완료
/// 시 띄워주고" — 예전엔 전용 화면 중앙 배너(AchievementBanner, 폐기됨)였다), 이
/// 목표 문구는 그대로 두다가 GameManager.BossPromptDelaySeconds 뒤에 발신되는
/// BossAltarObjectiveReady를 받은 뒤에야 "검은색 제단..." 문구로 바꾼다 — 알림을
/// 읽을 시간을 준 뒤에 다음 목표로 넘어가는 느낌을 주기 위해서(사용자 요청: "...라고
/// 잠시동안 뜨고 목표를 ...로 바꿔줘").
///
/// 2026-08-18 재수정: "로비화면에서는 목표와 타이머 UI가 보이지 않고 시간이
/// 흐르지 않아야 해. 배틀맵에서만.(혹은 포탈을 탄 이후에만)" — player.tscn이
/// 로비/배틀맵 양쪽에 다 인스턴스화되므로(CombatHud도 같이 따라옴), 이 Control
/// 자체는 그대로 두고 GameManager.CurrentState가 Combat일 때만 그린다(_Draw에서
/// 매 프레임 새로 확인 — Lobby/Combat 전환이 Player보다 늦게 _Ready되는 씬 구조라
/// 캐싱하면 첫 프레임에 잘못된 상태를 볼 수 있음). "시간이 흐르지 않아야 해"는
/// 이미 구조적으로 보장된다 — GameManager.ResetBattleObjective()(카운트다운을
/// 실제로 시작시키는 곳)가 CombatSession(배틀맵 전용)에서만 호출되고 LobbyRoot는
/// 부르지 않으므로, 로비에 있는 동안은 애초에 카운트다운 자체가 시작하지 않는다.
/// </summary>
public partial class BattleObjectiveHud : Control
{
    [Export] public float Margin = 16f;
    /// <summary>2026-08-18 재수정: "게임에 집중하느라 잘 안보이니 더 강조시켜줘" —
    /// 글자 크기를 키우고(20→26/16→20) 배경을 안 두던 걸 NoticeCenter와 같은
    /// 스타일의 반투명 패널로 감싸서, 3D 화면 위에 곧바로 텍스트만 있을 때보다
    /// 배경(지형/하늘 등)에 묻히지 않게 했다.</summary>
    [Export] public int TimerFontSize = 26;
    [Export] public int ObjectiveFontSize = 20;
    [Export] public float ObjectiveGap = 8f;
    [Export] public Color TimerColor = Colors.White;
    [Export] public Color ObjectiveColor = Colors.White;
    /// <summary>목표 문구의 현재 처치 수(예: "0"/20)만 노란색으로 표시(2026-08-18
    /// 사용자 요청: "0은 노란색으로 표시").</summary>
    [Export] public Color ObjectiveCountColor = new(1f, 0.85f, 0.25f, 1f);

    [Export] public Color BackgroundColor = new(0.04f, 0.04f, 0.06f, 0.72f);
    [Export] public float BackgroundPadding = 12f;

    /// <summary>재앙의 군단 소환까지 이 시간(초) 이하로 남으면 타이머 숫자를
    /// 강조색으로 바꿔서 임박했음을 알린다 — 소환 직후 몬스터가 몰려 렉이 심해질
    /// 수 있으니(MaxActiveMonsters로 완화됨) 미리 대비할 시간을 준다는 의미도
    /// 겸한다.</summary>
    [Export] public double LowTimeWarningThresholdSeconds = 10.0;
    [Export] public Color LowTimeWarningColor = new(0.95f, 0.35f, 0.3f, 1f);

    private const string LegionCountdownLabel = "재앙의 군단 소환까지";
    private const string LegionSummonedText = "재앙의 군단 소환됨";
    private const string ObjectiveLabelPrefix = "목표 : 일반 몬스터 처치 - ";
    private const string BossPromptText = "검은색 제단에서 F키를 눌러 보스 소환";

    private GameManager _gameManager = null!;
    private bool _showBossPrompt;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.BossAltarObjectiveReady += OnBossPromptReady;
    }

    public override void _ExitTree()
    {
        _gameManager.BossAltarObjectiveReady -= OnBossPromptReady;
    }

    private void OnBossPromptReady()
    {
        _showBossPrompt = true;
    }

    public override void _Process(double delta)
    {
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_gameManager.CurrentState != GameFlowState.Combat)
            return; // 로비 등 배틀맵이 아닌 곳에서는 아예 그리지 않는다.

        Font font = ThemeDB.FallbackFont;

        bool legionActive = _gameManager.LegionActive;
        double remaining = _gameManager.LegionRemainingSeconds;
        bool lowTimeWarning = !legionActive && remaining <= LowTimeWarningThresholdSeconds;
        Color timerValueColor = lowTimeWarning ? LowTimeWarningColor : TimerColor;

        string countText = $"{_gameManager.NormalMonsterKillCount}";
        string suffixText = $"/{GameManager.NormalMonsterKillTarget}";

        // 배경 패널 크기를 실제로 그릴 내용에 맞춰 먼저 잰다 — 상태(재앙의 군단
        // 활성/카운트다운, 보스 프롬프트/목표 문구)마다 줄 수와 폭이 달라서.
        float contentWidth = 0f;
        float contentHeight = 0f;
        void Measure(string text, int fontSize)
        {
            Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1f, fontSize);
            contentWidth = Mathf.Max(contentWidth, size.X);
            contentHeight += size.Y;
        }

        if (legionActive)
            Measure(LegionSummonedText, TimerFontSize);
        else
        {
            Measure(LegionCountdownLabel, ObjectiveFontSize);
            Measure(FormatTime(remaining), TimerFontSize);
        }
        contentHeight += ObjectiveGap;
        if (_showBossPrompt)
            Measure(BossPromptText, ObjectiveFontSize);
        else
            Measure(ObjectiveLabelPrefix + countText + suffixText, ObjectiveFontSize);

        float bgLeft = Size.X - Margin - contentWidth - BackgroundPadding;
        float bgTop = Margin - BackgroundPadding;
        var bgRect = new Rect2(new Vector2(bgLeft, bgTop),
            new Vector2(Size.X - Margin + BackgroundPadding - bgLeft, contentHeight + BackgroundPadding * 2f));
        DrawRect(bgRect, BackgroundColor, true);

        float y = Margin;

        if (legionActive)
        {
            y = DrawRightAlignedLine(font, LegionSummonedText, TimerFontSize, y, TimerColor);
        }
        else
        {
            y = DrawRightAlignedLine(font, LegionCountdownLabel, ObjectiveFontSize, y, TimerColor);
            y = DrawRightAlignedLine(font, FormatTime(remaining), TimerFontSize, y, timerValueColor);
        }

        y += ObjectiveGap;

        if (_showBossPrompt)
        {
            DrawRightAlignedLine(font, BossPromptText, ObjectiveFontSize, y, ObjectiveColor);
            return;
        }

        Vector2 prefixSize = font.GetStringSize(ObjectiveLabelPrefix, HorizontalAlignment.Left, -1f, ObjectiveFontSize);
        Vector2 countSize = font.GetStringSize(countText, HorizontalAlignment.Left, -1f, ObjectiveFontSize);
        Vector2 suffixSize = font.GetStringSize(suffixText, HorizontalAlignment.Left, -1f, ObjectiveFontSize);
        float totalWidth = prefixSize.X + countSize.X + suffixSize.X;

        float x = Size.X - Margin - totalWidth;
        float lineY = y + prefixSize.Y;
        DrawString(font, new Vector2(x, lineY), ObjectiveLabelPrefix, HorizontalAlignment.Left, -1f, ObjectiveFontSize, ObjectiveColor);
        x += prefixSize.X;
        DrawString(font, new Vector2(x, lineY), countText, HorizontalAlignment.Left, -1f, ObjectiveFontSize, ObjectiveCountColor);
        x += countSize.X;
        DrawString(font, new Vector2(x, lineY), suffixText, HorizontalAlignment.Left, -1f, ObjectiveFontSize, ObjectiveColor);
    }

    /// <summary>text를 우측 정렬해 top(그 줄의 위 경계)에 그리고, 다음 줄이 이어붙일
    /// 수 있도록 이 줄의 아래 경계(top + 텍스트 높이)를 반환한다.</summary>
    private float DrawRightAlignedLine(Font font, string text, int fontSize, float top, Color color)
    {
        Vector2 size = font.GetStringSize(text, HorizontalAlignment.Left, -1f, fontSize);
        Vector2 pos = new(Size.X - Margin - size.X, top + size.Y);
        DrawString(font, pos, text, HorizontalAlignment.Left, -1f, fontSize, color);
        return top + size.Y;
    }

    private static string FormatTime(double seconds)
    {
        int total = Mathf.FloorToInt((float)seconds);
        int minutes = total / 60;
        int secs = total % 60;
        return $"{minutes:00}:{secs:00}";
    }
}
