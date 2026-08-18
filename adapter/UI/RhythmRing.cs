using System.Collections.Generic;
using System.Linq;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 조준선을 감싸는 마름모형 리듬 판정 링 (제안서 목업의 "반투명한 리듬 UI").
/// 마커가 마름모 둘레(상->우->하->좌->상)를 한 비트에 한 바퀴씩 순환하고,
/// 상단 꼭짓점을 지나는 순간이 정박 — 그 타이밍에 클릭하면 Perfect에 가까워진다.
/// Conductor.GetBeatPhase()를 매 프레임 읽어 그리므로 별도 트윈/타이머가 필요 없다.
///
/// 구간 눈금: 한 비트를 0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5로 8등분해 표시 — 꼭짓점 4개가
/// 정박(0/1/2/3), 각 변의 중점이 엇박(.5)이다. 회전 속도 자체는 그대로 "한 비트에
/// 한 바퀴"이고, 0~3.5는 그 한 바퀴 안의 위치를 나타내는 눈금 라벨일 뿐이다.
///
/// 제안서 "추가 개선1": 마커가 도는 동안 클릭하면 그 위치에 잔상이 남아서
/// 플레이어가 방금 어떤 박자로 입력했는지 스스로 확인할 수 있다. 잔상은 한 바퀴가
/// 완전히 끝나는 순간이 아니라 그 살짝 전인 Conductor.MeasureTail(라벨 3.7) 시점에
/// 초기화된다 — 다음 비트 시작 전에 링이 잠깐 비워지는 여백을 줘서 새 비트를
/// 준비하는 느낌을 준다. 같은 시그널을 PlayerCombat의 콤보 판정도 함께 쓴다.
///
/// PlayerCombat.ComboMatched가 오면(악보가 실제로 매치돼서 스킬이 발동했을 때) 링보다
/// 훨씬 넓은 원형 범위가 초록색으로 잠깐 채워졌다가 사라진다 — SheetMusicPanel의 슬롯
/// 플래시와 같은 순간, 같은 색으로 "지금 콤보가 성공했다"를 화면에 크게 알려준다.
/// PlayerCombat.ComboFailed가 오면(뭔가 치긴 쳤는데 어떤 악보와도 안 맞았을 때) 같은
/// 자리가 빨간색으로 번쩍여서 "이번 마디는 실패"를 알려준다.
///
/// 장착 무기에 실제로 등록된 콤보가 하나라도 있으면(WeaponSheetMusicLibrary) 진한
/// 검은색 테두리 마름모를 그려서 콤보 판정이 시작되는 자리를 보여준다(2026-08-14
/// 사용자 요청 — SheetMusicPanel의 미리보기 슬롯에도 같은 표시가 있다). 이 표시는
/// 항상 0번째 눈금(상단 꼭짓점, 정박 0박) 고정이다(2026-08-14 재수정: "판정이
/// 0번째 칸에서 시작되기 때문, 악보별로 달라지는게 아니야") — 어떤 콤보의 첫
/// 노트가 실제로 몇 번째 칸이든 무관, 마디 판정 자체가 항상 0번째 칸부터 돈다.
/// </summary>
public partial class RhythmRing : Control
{
    [Export] public float Radius = 46f;
    [Export] public float NodeRadius = 5f;
    [Export] public float MarkerRadius = 5f;
    [Export] public float TrailRadius = 4f;
    [Export] public float TickLength = 10f;
    /// <summary>2026-08-18 피드백 대응: "점과 선이 구분이 안 간다(선이 너무 굵어서),
    /// 윤곽선도 잘 안 보인다" — 꼭짓점은 예전엔 변과 똑같은 색·굵기의 빈 고리
    /// (DrawArc)라 변 위에 겹치면 안 보였다. 지금은 변은 LineWidth로 얇게 하되
    /// 알파를 올려 또렷하게, 꼭짓점은 NodeColor로 꽉 찬 원(DrawCircle)을 그려서
    /// 선 위에서도 확실히 도드라지게 갈랐다.</summary>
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

    /// <summary>2026-08-18 사용자 요청: "롱노트시 노트 잔상에 웅웅거리는 듯한
    /// 차지하는 효과를 줘" → "롱노트 웅웅거리는 흔들림 더 강하게 해줘" →
    /// "롱노트 웅웅거리는거 좀 부자연스러우니 다른 방식으로 바꾸자. 조금 빛나는
    /// 형태로." → "롱노트 은은한 빛번짐 좀 번쩍이게 해줘"(Pow 3로 눌러 확 밝아졌다
    /// 빠르게 죽는 번쩍임 파형 + Hz/밝기/폭 확대) → 재수정: "빛번짐 조금
    /// 폭좁게 하고, 반짝임은 없애고, 예전의 파형 방식 처음 수치대로 넣자" —
    /// Pow 3 번쩍임 파형은 폐기하고 맨 처음의 부드러운 단일 사인파 맥동으로
    /// 되돌렸다(Hz/밝기 원래 수치 그대로). 폭만 원래보다 조금 더 좁게
    /// 줄였다(위치는 여전히 흔들지 않는다).</summary>
    [Export] public float GlowPulseHz = 1.6f;
    [Export] public float GlowWidth = 6f;
    [Export] public float GlowMinAlpha = 0.15f;
    [Export] public float GlowMaxAlpha = 0.55f;

    /// <summary>2026-08-18 사용자 요청: "롱노트 차지 중에 하얀색 반짝임 같이
    /// 추가해줘. 은은하게" — 위 원소색 빛 번짐과 별개로, 흰색 얇은 선을 트레일
    /// 중심에 한 겹 더 올려서 은은한 하이라이트를 준다. 원소색 번짐과 다른
    /// 속도/위상으로 맥동시켜(GlowPulseHz와 안 겹치게) 서로 살짝 어긋나며
    /// 반짝이게 했다 — 알파 상한을 낮게 잡아(ShimmerMaxAlpha) "은은하게"를
    /// 지킨다.</summary>
    [Export] public Color ShimmerColor = Colors.White;
    [Export] public float ShimmerPulseHz = 0.9f;
    [Export] public float ShimmerMinAlpha = 0.05f;
    [Export] public float ShimmerMaxAlpha = 0.3f;

    /// <summary>2026-08-18 사용자 요청: "정확도 판정에 가까운 클릭시 한번 잔상이
    /// 번쩍이는 듯한 이펙트 넣어줘" → "단일 클릭도 잔상 번쩍임 생기게 해줘. great도
    /// 생기게 해주되, perfect 에는 반짝이는 마름모 모양 초록 이펙트가 같이 뜨게."
    /// → "반짝거리는 이펙트 더 크게 해줘" → 재수정: "반짝임 이펙트는 더
    /// 확대시켜봐. perfect의 초록빛도." — 찍힌 순간부터 JudgmentFlashDuration
    /// 동안 흰 고리가 확 퍼졌다 옅어지는 "핑"을 Perfect/Great 둘 다에게 주고,
    /// Perfect에는 그 위에 반짝이는 초록 마름모를 하나 더 겹쳐 그려서 차별화한다
    /// (단일 클릭이든 롱노트 시작 눈금이든 JudgmentMade를 그대로 타므로 둘 다
    /// 적용됨). Tween 대신 각 점이 찍힌 시각(AddedAtMs)을 기억해뒀다가 _Draw에서
    /// 그 시각으로부터 지난 시간만 계산하는 방식 — 트레일 점이 여러 개 동시에
    /// 있을 수 있어서 점마다 독립된 타이머가 필요한데, Tween 인스턴스를 그만큼
    /// 만드는 것보다 이쪽이 간단하다.</summary>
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

    /// <summary>끝난(뗐거나 강제 종료된) 롱노트의 시작~끝 구간. 누르는 동안의 잔상은
    /// _Draw()에서 PlayerCombat.HeldWeaponId를 폴링해 매 프레임 다시 그리지만,
    /// 뗀 뒤에는 그 방법으로 더 이상 그릴 수 없으므로 — 뗀 순간의 구간을 여기 얼려서
    /// 담아두고 마디가 끝날 때까지(_trail과 같은 시점) 계속 그려준다.</summary>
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

    /// <summary>2026-08-18 사용자 요청: "롱노트 뗄때도 판정 들어가잖아? 반짝임
    /// 넣어줘" — 롱노트를 뗀 순간도(startLabel이 아니라 endLabel, 즉 뗀 지점)
    /// 등급 판정이 나므로, 단일 클릭과 똑같이 _trail에 넣어서 DrawJudgmentFlash가
    /// 그 지점에 Perfect/Great 핑(+Perfect면 초록 마름모)을 띄우게 한다.</summary>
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

        // 지금 차지 중인 우클릭 — 매 프레임 지금 위치까지 다시 그려서 살아있게.
        // glow: true — "차지 중"에만 은은하게 빛나는 맥동을 준다(뗀 뒤 얼려진
        // _holdTrails는 더 이상 차지 중이 아니므로 빛나지 않는다).
        if (_combat.HeldWeaponId is { } heldWeaponId)
            DrawHoldTrail(corners, (float)_combat.HeldStartLabel, (float)LabelPosition(), ElementColor.For(heldWeaponId), glow: true);

        Vector2 markerPos = PositionOnPerimeter(corners, (float)LabelPosition());
        DrawCircle(markerPos, MarkerRadius, MarkerColor);
    }

    /// <summary>롱노트를 누르고 있는 동안 링 둘레를 따라 시작 지점부터 지금 마커
    /// 위치까지 두꺼운 선으로 이어 그린다 — 누르고 있는 시간만큼 잔상이 길게
    /// 남아서, 얼마나 오래 붙잡고 있었는지(그리고 놓지 않고 있다는 것 자체)를
    /// 한눈에 보여준다. _trail의 점 잔상과 달리 매 프레임 지금 위치까지 다시 그림.
    /// glow=true면(지금 차지 중인 것만) 선 위에 더 굵고 옅은 색을 겹쳐 그려 빛
    /// 번짐을 흉내내고, 그 알파를 부드러운 사인파로 맥동시켜 "은은하게 빛나며
    /// 차지하는" 느낌을 낸다 — 위치는 흔들지 않는다. 그 위에 흰색 하이라이트를
    /// 한 겹 더(다른 속도로 맥동) 얹어 은은한 반짝임을 더한다.</summary>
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
    /// 퍼지는 흰 고리 — elapsedSeconds가 그 문턱을 넘으면(이미 오래된 점) 아무것도
    /// 안 그린다. Perfect는 그 위에 반짝이는 초록 마름모를 추가로 겹쳐서 Great와
    /// 구분되게 한다.</summary>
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

    /// <summary>장착 무기에 실제로 뭔가 있는(IsEmpty가 아닌) 콤보 악보가 하나라도
    /// 등록돼 있는지 — 있어야만 시작점 마커를 그린다(콤보가 아예 없는 무기라면
    /// "시작점"이라는 개념 자체가 의미 없으므로).</summary>
    private bool HasAnyCombo()
    {
        var preset = WeaponSheetMusicLibrary.Find(_gameManager.EquippedWeaponId);
        return preset is not null && preset.Slots.Any(sheet => !sheet.IsEmpty);
    }

    /// <summary>콤보 시작 눈금 위에 진한 검은색 테두리 마름모를 겹쳐 그린다 —
    /// SheetMusicPanel.DrawStartMarker와 같은 표시(2026-08-14 사용자 요청).</summary>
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
