using System.Collections.Generic;
using System.Linq;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 조준선을 감싸는 마름모형 리듬 판정 링. 마커가 마름모 둘레(상→우→하→좌→상)를
/// 한 비트에 한 바퀴씩 순환하고, 상단 꼭짓점을 지나는 순간이 정박이다.
/// Conductor.GetBeatPhase()를 매 프레임 읽어 그리므로 별도 트윈/타이머가 필요 없다.
///
/// 구간 눈금: 한 비트를 0~3.5로 8등분해 표시 — 꼭짓점 4개가 정박(0/1/2/3),
/// 각 변의 중점이 엇박(.5)이다.
///
/// 마커가 도는 동안 클릭하면 그 위치에 잔상이 남아 방금 어떤 박자로 입력했는지
/// 보여준다. 잔상은 한 바퀴가 끝나기 살짝 전인 Conductor.MeasureTail 시점에
/// 초기화되어, 다음 비트 시작 전에 링이 잠깐 비워지는 여백이 생긴다. 같은
/// 시그널을 PlayerCombat의 콤보 판정도 함께 쓴다.
///
/// PlayerCombat.ComboMatched가 오면 링보다 넓은 원형 범위가 초록색으로 잠깐
/// 채워졌다 사라지고, ComboFailed가 오면 같은 자리가 빨간색으로 번쩍인다.
///
/// 장착 무기에 등록된 콤보가 하나라도 있으면(WeaponSheetMusicLibrary) 진한
/// 검은색 테두리 마름모로 콤보 판정 시작점을 표시한다 — 어떤 콤보든 마디 판정
/// 자체는 항상 0번째 눈금(상단 꼭짓점)부터 돌기 때문에 이 표시는 위치 고정이다.
/// </summary>
public partial class RhythmRing : Control
{
    [Export] public float Radius = 46f;
    [Export] public float NodeRadius = 5f;
    [Export] public float MarkerRadius = 5f;
    [Export] public float TrailRadius = 4f;
    [Export] public float TickLength = 10f;
    /// <summary>마름모 테두리 변의 두께(px) — 꼭짓점은 별도로 NodeColor 꽉 찬 원
    /// (DrawCircle)으로 그려서 변과 구분되게 한다.</summary>
    [Export] public float LineWidth = 1.5f;
    [Export] public Color RingColor = new(1f, 1f, 1f, 0.5f);
    [Export] public Color NodeColor = new(1f, 1f, 1f, 0.85f);
    [Export] public Color MarkerColor = new(1f, 0.85f, 0.3f, 1f);
    [Export] public Color ComboSuccessColor = new(0.35f, 0.95f, 0.45f, 0.45f);
    [Export] public Color ComboFailColor = new(0.95f, 0.25f, 0.25f, 0.45f);
    [Export] public float ComboFlashRadius = 160f;
    [Export] public float ComboFlashDuration = 0.35f;
    /// <summary>콤보 시작점 표시용 진한 테두리 마름모 — SheetMusicPanel의
    /// StartMarker*와 같은 자리.</summary>
    [Export] public Color StartMarkerColor = new(0.05f, 0.05f, 0.05f, 1f);
    [Export] public float StartMarkerRadius = 9f;
    [Export] public float StartMarkerBorderWidth = 2.5f;

    /// <summary>롱노트 차지 중 트레일에 겹쳐 그리는 은은한 빛 번짐 — 사인파로
    /// 밝기가 맥동하며, 위치 자체는 흔들지 않는다.</summary>
    [Export] public float GlowPulseHz = 1.6f;
    [Export] public float GlowWidth = 6f;
    [Export] public float GlowMinAlpha = 0.15f;
    [Export] public float GlowMaxAlpha = 0.55f;

    /// <summary>차지 중 트레일에 한 겹 더 올리는 흰색 하이라이트 — 위 빛 번짐과
    /// 다른 속도/위상으로 맥동해서(GlowPulseHz와 안 겹침) 서로 어긋나며
    /// 반짝인다.</summary>
    [Export] public Color ShimmerColor = Colors.White;
    [Export] public float ShimmerPulseHz = 0.9f;
    [Export] public float ShimmerMinAlpha = 0.05f;
    [Export] public float ShimmerMaxAlpha = 0.3f;

    /// <summary>클릭 판정 순간부터 JudgmentFlashDuration 동안 흰 고리가 퍼졌다
    /// 옅어지는 "핑"을 Perfect/Great 둘 다에 주고, Perfect에는 반짝이는 초록
    /// 마름모를 하나 더 겹쳐 차별화한다. Tween 대신 각 점이 찍힌 시각(AddedAtMs)을
    /// 기억해뒀다가 _Draw에서 경과 시간을 계산하는 방식 — 트레일 점이 여러 개
    /// 동시에 있어도 점마다 독립된 타이머가 필요 없다.</summary>
    [Export] public float JudgmentFlashDuration = 0.3f;
    [Export] public float JudgmentFlashMaxScale = 6.5f;
    [Export] public Color JudgmentFlashColor = Colors.White;
    [Export] public float PerfectDiamondMaxScale = 5.5f;
    [Export] public Color PerfectDiamondColor = new(0.35f, 0.95f, 0.45f, 0.95f);
    private const string PerfectGrade = "Perfect";
    private const string GreatGrade = "Great";

    private Conductor _conductor = null!;
    private GameManager _gameManager = null!;
    private PlayerCombat _combat = null!;
    private readonly List<(float LabelPosition, Color Color, string Grade, double AddedAtMs)> _trail = new();

    /// <summary>끝난(뗐거나 강제 종료된) 롱노트의 시작~끝 구간 — 누르는 동안은
    /// _Draw가 PlayerCombat.HeldWeaponId를 폴링해 매 프레임 다시 그리지만, 뗀
    /// 뒤에는 그 방법을 못 쓰므로 뗀 순간의 구간을 여기 얼려서 마디가 끝날
    /// 때까지 계속 그린다.</summary>
    private readonly List<(float From, float To, Color Color)> _holdTrails = new();
    private float _flashAlpha;
    private Color _flashColor;
    private Tween? _flashTween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _conductor = GetNode<Conductor>("/root/Conductor");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _combat = GetNode<PlayerCombat>("%Combat");
        _combat.JudgmentMade += OnJudgmentMade;
        _combat.ComboMatched += OnComboMatched;
        _combat.ComboFailed += OnComboFailed;
        _combat.HoldNoteEnded += OnHoldNoteEnded;
        _conductor.MeasureTail += OnMeasureTail;
    }

    public override void _ExitTree()
    {
        _combat.JudgmentMade -= OnJudgmentMade;
        _combat.ComboMatched -= OnComboMatched;
        _combat.ComboFailed -= OnComboFailed;
        _combat.HoldNoteEnded -= OnHoldNoteEnded;
        _conductor.MeasureTail -= OnMeasureTail;
    }

    private void OnJudgmentMade(string weaponId, string grade)
    {
        _trail.Add((LabelPosition(), ElementColor.For(weaponId), grade, Time.GetTicksMsec()));
    }

    /// <summary>롱노트를 뗀 순간(endLabel)도 등급 판정이 나므로, 단일 클릭과
    /// 똑같이 _trail에 넣어 DrawJudgmentFlash가 그 지점에 판정 이펙트를 띄우게
    /// 한다.</summary>
    private void OnHoldNoteEnded(string weaponId, double startLabel, double endLabel, string grade)
    {
        Color color = ElementColor.For(weaponId);
        _holdTrails.Add(((float)startLabel, (float)endLabel, color));
        _trail.Add(((float)endLabel, color, grade, Time.GetTicksMsec()));
    }

    private void OnComboMatched(string skillId) => Flash(ComboSuccessColor);

    private void OnComboFailed() => Flash(ComboFailColor);

    private void Flash(Color color)
    {
        _flashColor = color;
        _flashTween?.Kill();
        SetFlashAlpha(1f);
        _flashTween = CreateTween();
        _flashTween.TweenMethod(Callable.From<float>(SetFlashAlpha), 1f, 0f, ComboFlashDuration);
    }

    private void SetFlashAlpha(float alpha)
    {
        _flashAlpha = alpha;
        QueueRedraw();
    }

    private void OnMeasureTail()
    {
        _trail.Clear();
        _holdTrails.Clear();
    }

    public override void _Process(double delta)
    {
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 center = Size / 2f;
        Vector2[] corners = DiamondGeometry.BuildCorners(center, Radius);

        if (_flashAlpha > 0f)
        {
            Color flash = _flashColor with { A = _flashColor.A * _flashAlpha };
            DrawCircle(center, ComboFlashRadius, flash);
        }

        for (int i = 0; i < corners.Length; i++)
            DrawLine(corners[i], corners[(i + 1) % corners.Length], RingColor, LineWidth);
        foreach (var corner in corners)
            DrawCircle(corner, NodeRadius, NodeColor);

        // 각 변 중점의 엇박(.5) 눈금 — 변에 수직인 일직선.
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 a = corners[i];
            Vector2 b = corners[(i + 1) % corners.Length];
            Vector2 mid = DiamondGeometry.EdgeMidpoint(corners, i);
            Vector2 normal = (b - a).Normalized().Orthogonal();
            DrawLine(mid - normal * TickLength / 2f, mid + normal * TickLength / 2f, RingColor, LineWidth);
        }

        if (HasAnyCombo())
            DrawStartMarker(corners[0]);

        double nowMs = Time.GetTicksMsec();
        foreach (var (labelPosition, color, grade, addedAtMs) in _trail)
        {
            Vector2 pos = PositionOnPerimeter(corners, labelPosition);
            DrawCircle(pos, TrailRadius, color);
            DrawJudgmentFlash(pos, grade, (nowMs - addedAtMs) / 1000.0);
        }

        // 이미 끝난(뗀) 롱노트 — 시작~끝 구간을 얼려서 마디가 끝날 때까지 계속 표시.
        foreach (var (from, to, color) in _holdTrails)
            DrawHoldTrail(corners, from, to, color);

        // 지금 차지 중인 우클릭 — 매 프레임 지금 위치까지 다시 그린다. glow=true로
        // 차지 중에만 빛나는 맥동을 준다.
        if (_combat.HeldWeaponId is { } heldWeaponId)
            DrawHoldTrail(corners, (float)_combat.HeldStartLabel, (float)LabelPosition(), ElementColor.For(heldWeaponId), glow: true);

        Vector2 markerPos = PositionOnPerimeter(corners, (float)LabelPosition());
        DrawCircle(markerPos, MarkerRadius, MarkerColor);
    }

    /// <summary>롱노트를 누르는 동안 링 둘레를 따라 시작 지점부터 지금 마커
    /// 위치까지 두꺼운 선으로 이어 그린다 — _trail의 점 잔상과 달리 매 프레임
    /// 다시 그린다. glow=true면 선 위에 빛 번짐(사인파로 알파 맥동)과 흰색
    /// 하이라이트를 겹쳐 그려 차지 중임을 보여준다.</summary>
    private void DrawHoldTrail(Vector2[] corners, float fromLabel, float toLabel, Color color, bool glow = false)
    {
        float from = Mathf.PosMod(fromLabel, corners.Length);
        float to = toLabel < from ? toLabel + corners.Length : toLabel; // 마디 경계를 넘나드는 홀드도 앞 방향으로

        const int steps = 24;
        float width = TrailRadius * 1.5f;
        Color glowColor = default;
        Color shimmerColor = default;
        if (glow)
        {
            double now = Time.GetTicksMsec() / 1000.0;
            float pulse = 0.5f + 0.5f * Mathf.Sin((float)now * GlowPulseHz * Mathf.Tau);
            glowColor = color with { A = Mathf.Lerp(GlowMinAlpha, GlowMaxAlpha, pulse) };

            float shimmerPulse = 0.5f + 0.5f * Mathf.Sin((float)now * ShimmerPulseHz * Mathf.Tau + 1.7f);
            shimmerColor = ShimmerColor with { A = Mathf.Lerp(ShimmerMinAlpha, ShimmerMaxAlpha, shimmerPulse) };
        }

        Vector2 prev = PositionOnPerimeter(corners, from);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 point = PositionOnPerimeter(corners, from + (to - from) * i / steps);
            if (glow)
                DrawLine(prev, point, glowColor, width + GlowWidth);
            DrawLine(prev, point, color, width);
            if (glow)
                DrawLine(prev, point, shimmerColor, width * 0.55f);
            prev = point;
        }
    }

    /// <summary>Perfect/Great 판정 잔상 점 위에 한 번(JudgmentFlashDuration 동안)
    /// 퍼지는 흰 고리 — 그 시간이 지난 점은 안 그린다. Perfect는 반짝이는 초록
    /// 마름모를 추가로 겹쳐 Great와 구분되게 한다.</summary>
    private void DrawJudgmentFlash(Vector2 position, string grade, double elapsedSeconds)
    {
        bool isPerfect = grade == PerfectGrade;
        if (!isPerfect && grade != GreatGrade)
            return;
        if (elapsedSeconds < 0.0 || elapsedSeconds >= JudgmentFlashDuration)
            return;

        float t = (float)(elapsedSeconds / JudgmentFlashDuration);
        float ringRadius = Mathf.Lerp(TrailRadius, TrailRadius * JudgmentFlashMaxScale, t);
        Color ringColor = JudgmentFlashColor with { A = JudgmentFlashColor.A * (1f - t) };
        DrawArc(position, ringRadius, 0f, Mathf.Tau, 24, ringColor, 3f);

        if (!isPerfect)
            return;

        float diamondRadius = Mathf.Lerp(TrailRadius * 0.8f, TrailRadius * PerfectDiamondMaxScale, t);
        Vector2[] diamond = DiamondGeometry.BuildCorners(position, diamondRadius);
        Color diamondColor = PerfectDiamondColor with { A = PerfectDiamondColor.A * (1f - t) };
        Vector2[] outline = { diamond[0], diamond[1], diamond[2], diamond[3], diamond[0] };
        DrawColoredPolygon(diamond, diamondColor with { A = diamondColor.A * 0.35f });
        DrawPolyline(outline, diamondColor, 4f);
    }

    private float LabelPosition() => (float)_conductor.GetMeasureLabel();

    /// <summary>지금 쓸 수 있는 콤보 악보(전투 중에는 해금한 것만)가 하나라도 있는지 —
    /// 있어야만 시작점 마커를 그린다.</summary>
    private bool HasAnyCombo()
    {
        var preset = _gameManager.GetActiveSheetMusic(_gameManager.EquippedWeaponId);
        return preset is not null && preset.Slots.Any(sheet => !sheet.IsEmpty);
    }

    /// <summary>콤보 시작 눈금 위에 진한 검은색 테두리 마름모를 겹쳐 그린다 —
    /// SheetMusicPanel.DrawStartMarker와 같은 표시.</summary>
    private void DrawStartMarker(Vector2 position)
    {
        Vector2[] marker = DiamondGeometry.BuildCorners(position, StartMarkerRadius);
        Vector2[] outline = { marker[0], marker[1], marker[2], marker[3], marker[0] };
        DrawPolyline(outline, StartMarkerColor, StartMarkerBorderWidth);
    }

    /// <summary>labelPosition은 0 이상 corners.Length 미만 — 정수부가 지나온 변의
    /// 인덱스, 소수부가 그 변 위에서의 진행률.</summary>
    private static Vector2 PositionOnPerimeter(Vector2[] corners, float labelPosition)
    {
        float wrapped = Mathf.PosMod(labelPosition, corners.Length);
        int index = Mathf.Clamp((int)wrapped, 0, corners.Length - 1);
        float t = wrapped - index;
        return corners[index].Lerp(corners[(index + 1) % corners.Length], t);
    }
}
