using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 화면 좌상단에 현재 장착 무기에 대응하는 "악보" 프리셋의 4개 슬롯을 보여준다.
/// 슬롯 하나하나는 박자가 아니라 완성된 악보(SheetMusic) 통째 하나이고, 각 슬롯은
/// 중앙의 RhythmRing과 똑같은 마름모 모양으로 그려서 어느 눈금에 어떤 무기가 있는지
/// 한눈에 보이게 한다 — 꼭짓점 4개는 정박(0/1/2/3), 각 변 중점은 엇박(.5). 노트가
/// 있으면 그 무기 색(ElementColor)으로 채운 점, 없으면 빈 고리만.
///
/// 콤보는 예전에 왼손/오른손 원소 조합으로 SheetMusicLibrary를 조회했는데, 장비가
/// 단일 무기 하나로 바뀌면서(2026-08-14 사용자 요청) WeaponSheetMusicLibrary로
/// 대체됐다 — Refresh()가 장착 무기 ID로 그 라이브러리를 조회한다.
///
/// 콤보로 발동하는 버프(예: 산탄총의 "산탄 강화")의 단계/지속시간 표시는 이 패널이
/// 아니라 별도의 BuffBar가 맡는다(2026-08-14, "버프 시스템을 만들자" 요청) —
/// 여기는 순수하게 악보 4슬롯만 그린다.
/// </summary>
public partial class SheetMusicPanel : Control
{
    /// <summary>2026-08-14 재수정: "왼쪽위 악보 크기 1.5배 늘려줘, 잘 안보인다" —
    /// 아래 크기 관련 Export들을 전부 이전 값의 1.5배로 올렸다(48→72 등).
    /// 2026-08-18 재수정: "악보 위치를 조금 내리고 체력 UI를 그 위로 올려줘. 악보
    /// 크기 조금만 줄이고" — 체력바가 그 자리에 새로 얹히면서 크기를 살짝
    /// 줄였다(72→60 등, 1.5배 확대 대비 약 83%로 소폭 축소).</summary>
    [Export] public float SlotSize = 60f;
    [Export] public float SlotGap = 10f;
    [Export] public float DiamondRadius = 20f;
    [Export] public float NodeRadius = 5f;
    [Export] public float HalfBeatNodeRadius = 3.75f;
    /// <summary>2026-08-18 피드백 대응: "점과 선이 구분이 안 간다(선이 너무 굵어서),
    /// 윤곽선도 잘 안 보인다" — 테두리·홀드 연결선은 LineWidth/HoldConnectorWidth로
    /// 가늘게 하고 대신 색을 진하게(알파↑) 해서 옅어도 또렷하게, 반대로 눈금(점)은
    /// EmptyBeatLineWidth로 테두리보다 굵게 그려서 선 위에 있어도 눈에 띄게 했다.</summary>
    [Export] public float LineWidth = 1.25f;
    [Export] public float HoldConnectorWidth = 3f;
    [Export] public Color BorderColor = new(1f, 1f, 1f, 0.5f);
    [Export] public Color EmptyBeatColor = new(1f, 1f, 1f, 0.75f);
    [Export] public float EmptyBeatLineWidth = 2.25f;
    [Export] public Color ComboFlashColor = new(0.35f, 0.95f, 0.45f, 0.7f);
    [Export] public float ComboFlashDuration = 0.35f;
    /// <summary>콤보 시작점 표시용 진한 테두리 마름모(2026-08-14 사용자 요청: "콤보의
    /// 시작 지점을 알게 하기 위함") — 항상 0번째 눈금(꼭짓점, 정박 0박) 고정이다
    /// (2026-08-14 재수정: "판정이 0번째 칸에서 시작되기 때문, 악보별로 달라지는게
    /// 아니야"). 그 악보의 첫 노트가 실제로 몇 번째 칸이든 무관 — 판정 자체가 항상
    /// 0번째 칸부터 도니까 시작점 표시도 항상 거기 고정.</summary>
    [Export] public Color StartMarkerColor = new(0.05f, 0.05f, 0.05f, 1f);
    [Export] public float StartMarkerRadius = 7.5f;
    [Export] public float StartMarkerBorderWidth = 3f;

    private GameManager _gameManager = null!;
    private PlayerCombat _combat = null!;
    private readonly SheetMusic?[] _currentSheets = new SheetMusic?[WeaponSheetMusicPreset.SlotCount];
    private float _flashAlpha;
    private int _flashSlotIndex = -1;
    private Tween? _flashTween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _combat = GetNode<PlayerCombat>("%Combat");

        _gameManager.EquippedWeaponChanged += OnLoadoutChanged;
        _combat.ComboMatched += OnComboMatched;
        Refresh();
    }

    public override void _ExitTree()
    {
        _gameManager.EquippedWeaponChanged -= OnLoadoutChanged;
        _combat.ComboMatched -= OnComboMatched;
    }

    private void OnLoadoutChanged(string weaponId) => Refresh();

    private void OnComboMatched(string skillId)
    {
        int slotIndex = System.Array.FindIndex(_currentSheets, s => s?.SkillId == skillId);
        if (slotIndex < 0)
            return;

        _flashSlotIndex = slotIndex;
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

    private void Refresh()
    {
        var preset = WeaponSheetMusicLibrary.Find(_gameManager.EquippedWeaponId);
        for (int i = 0; i < _currentSheets.Length; i++)
            _currentSheets[i] = preset?.Slots[i];

        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < WeaponSheetMusicPreset.SlotCount; i++)
        {
            Vector2 origin = new(i * (SlotSize + SlotGap), 0);

            if (_flashAlpha > 0f && i == _flashSlotIndex)
            {
                Color flash = ComboFlashColor with { A = ComboFlashColor.A * _flashAlpha };
                DrawRect(new Rect2(origin, new Vector2(SlotSize, SlotSize)), flash, true);
            }

            DrawRect(new Rect2(origin, new Vector2(SlotSize, SlotSize)), BorderColor, false, LineWidth);
            DrawSlotDiamond(origin + new Vector2(SlotSize, SlotSize) / 2f, _currentSheets[i]);
        }
    }

    private void DrawSlotDiamond(Vector2 center, SheetMusic? sheet)
    {
        Vector2[] corners = DiamondGeometry.BuildCorners(center, DiamondRadius);

        for (int i = 0; i < corners.Length; i++)
            DrawLine(corners[i], corners[(i + 1) % corners.Length], BorderColor, LineWidth);

        if (sheet is not null)
            DrawHoldConnectors(corners, sheet);

        // 꼭짓점 = 정박(0/1/2/3) = Beats의 짝수 인덱스.
        for (int i = 0; i < corners.Length; i++)
            DrawTick(corners[i], sheet?.Beats[i * SheetMusic.TicksPerBeat], NodeRadius);

        // 각 변 중점 = 엇박(.5) = Beats의 홀수 인덱스.
        for (int i = 0; i < corners.Length; i++)
        {
            Vector2 mid = DiamondGeometry.EdgeMidpoint(corners, i);
            DrawTick(mid, sheet?.Beats[i * SheetMusic.TicksPerBeat + 1], HalfBeatNodeRadius);
        }

        if (sheet is not null && !sheet.IsEmpty)
            DrawStartMarker(corners[0]);
    }

    /// <summary>콤보 시작 눈금 위에 진한 검은색 테두리 마름모를 겹쳐 그린다 —
    /// 그 자리의 원소 색 점은 그대로 두고 테두리만 얹으므로 "여기부터 시작"이라는
    /// 정보가 추가되는 것이지 기존 표시를 가리지 않는다.</summary>
    private void DrawStartMarker(Vector2 position)
    {
        Vector2[] marker = DiamondGeometry.BuildCorners(position, StartMarkerRadius);
        Vector2[] outline = { marker[0], marker[1], marker[2], marker[3], marker[0] };
        DrawPolyline(outline, StartMarkerColor, StartMarkerBorderWidth);
    }

    /// <summary>롱노트(HoldStart→Hold→...→HoldEnd)는 눈금 점만으로는 단일 노트
    /// 여러 개와 구분이 안 되므로, 이어지는 두 눈금 사이를 두꺼운 선으로 연결해서
    /// "하나로 이어진 노트"라는 걸 보여준다.</summary>
    private void DrawHoldConnectors(Vector2[] corners, SheetMusic sheet)
    {
        for (int i = 0; i < SheetMusic.TickCount - 1; i++)
        {
            if (sheet.Beats[i] is not { Kind: NoteKind.HoldStart or NoteKind.Hold } from)
                continue;
            if (sheet.Beats[i + 1] is not { } to || to.ElementId != from.ElementId)
                continue;
            if (to.Kind is not (NoteKind.Hold or NoteKind.HoldEnd))
                continue;

            DrawLine(PositionForIndex(corners, i), PositionForIndex(corners, i + 1), ElementColor.For(from.ElementId), HoldConnectorWidth);
        }
    }

    /// <summary>Beats 인덱스(0~7) 하나를 다이아몬드 위 좌표로. 짝수는 꼭짓점(정박),
    /// 홀수는 변 중점(엇박) — DrawSlotDiamond가 따로 도는 두 루프와 같은 매핑.</summary>
    private static Vector2 PositionForIndex(Vector2[] corners, int index) =>
        index % SheetMusic.TicksPerBeat == 0
            ? corners[index / SheetMusic.TicksPerBeat]
            : DiamondGeometry.EdgeMidpoint(corners, index / SheetMusic.TicksPerBeat);

    private void DrawTick(Vector2 position, BeatNote? beat, float radius)
    {
        if (beat is null)
            DrawArc(position, radius, 0f, Mathf.Tau, 16, EmptyBeatColor, EmptyBeatLineWidth);
        else
            DrawCircle(position, radius, ElementColor.For(beat.ElementId));
    }
}
