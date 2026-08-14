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
    [Export] public float NodeRadius = 6f;
    [Export] public float MarkerRadius = 5f;
    [Export] public float TrailRadius = 4f;
    [Export] public float TickLength = 10f;
    [Export] public Color RingColor = new(1f, 1f, 1f, 0.35f);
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

    private Conductor _conductor = null!;
    private GameManager _gameManager = null!;
    private PlayerCombat _combat = null!;
    private readonly List<(float LabelPosition, Color Color)> _trail = new();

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
        _trail.Add((LabelPosition(), ElementColor.For(weaponId)));
    }

    private void OnHoldNoteEnded(string weaponId, double startLabel, double endLabel, string grade)
    {
        _holdTrails.Add(((float)startLabel, (float)endLabel, ElementColor.For(weaponId)));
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
            DrawLine(corners[i], corners[(i + 1) % corners.Length], RingColor, 2f);
        foreach (var corner in corners)
            DrawArc(corner, NodeRadius, 0f, Mathf.Tau, 24, RingColor, 2f);

        // 각 변 중점의 엇박(.5) 눈금 — 변에 수직인 일직선.
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 a = corners[i];
            Vector2 b = corners[(i + 1) % corners.Length];
            Vector2 mid = DiamondGeometry.EdgeMidpoint(corners, i);
            Vector2 normal = (b - a).Normalized().Orthogonal();
            DrawLine(mid - normal * TickLength / 2f, mid + normal * TickLength / 2f, RingColor, 2f);
        }

        if (HasAnyCombo())
            DrawStartMarker(corners[0]);

        foreach (var (labelPosition, color) in _trail)
            DrawCircle(PositionOnPerimeter(corners, labelPosition), TrailRadius, color);

        // 이미 끝난(뗀) 롱노트 — 시작~끝 구간을 얼려서 마디가 끝날 때까지 계속 표시.
        foreach (var (from, to, color) in _holdTrails)
            DrawHoldTrail(corners, from, to, color);

        // 지금 차지 중인 우클릭 — 매 프레임 지금 위치까지 다시 그려서 살아있게.
        if (_combat.HeldWeaponId is { } heldWeaponId)
            DrawHoldTrail(corners, (float)_combat.HeldStartLabel, (float)LabelPosition(), ElementColor.For(heldWeaponId));

        Vector2 markerPos = PositionOnPerimeter(corners, (float)LabelPosition());
        DrawCircle(markerPos, MarkerRadius, MarkerColor);
    }

    /// <summary>롱노트를 누르고 있는 동안 링 둘레를 따라 시작 지점부터 지금 마커
    /// 위치까지 두꺼운 선으로 이어 그린다 — 누르고 있는 시간만큼 잔상이 길게
    /// 남아서, 얼마나 오래 붙잡고 있었는지(그리고 놓지 않고 있다는 것 자체)를
    /// 한눈에 보여준다. _trail의 점 잔상과 달리 매 프레임 지금 위치까지 다시 그림.</summary>
    private void DrawHoldTrail(Vector2[] corners, float fromLabel, float toLabel, Color color)
    {
        float from = Mathf.PosMod(fromLabel, corners.Length);
        float to = toLabel < from ? toLabel + corners.Length : toLabel; // 마디 경계를 넘나드는 홀드도 앞 방향으로

        const int steps = 24;
        Vector2 prev = PositionOnPerimeter(corners, from);
        for (int i = 1; i <= steps; i++)
        {
            Vector2 point = PositionOnPerimeter(corners, from + (to - from) * i / steps);
            DrawLine(prev, point, color, TrailRadius * 2f);
            prev = point;
        }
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
