using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 화면 좌상단에 현재 로드아웃(왼손/오른손 원소)에 대응하는 "악보" 프리셋의 4개
/// 슬롯을 보여준다. 슬롯 하나하나는 박자가 아니라 완성된 악보(SheetMusic) 통째
/// 하나이고, 각 슬롯은 중앙의 RhythmRing과 똑같은 마름모 모양으로 그려서 어느
/// 눈금에 어떤 원소가 있는지 한눈에 보이게 한다 — 꼭짓점 4개는 정박(0/1/2/3), 각
/// 변 중점은 엇박(.5). 원소가 있으면 그 원소 색(ElementColor)으로 채운 점, 없으면
/// 빈 고리만.
/// GameManager의 로드아웃 시그널을 구독해서 원소를 바꿀 때마다 프리셋을 다시 찾는다.
/// PlayerCombat.ComboMatched가 오면(마디 판정에서 실제로 악보가 매치됐을 때) 매치된
/// 그 슬롯만 초록색으로 잠깐 번쩍인다.
/// </summary>
public partial class SheetMusicPanel : Control
{
    [Export] public float SlotSize = 48f;
    [Export] public float SlotGap = 8f;
    [Export] public float DiamondRadius = 16f;
    [Export] public float NodeRadius = 4f;
    [Export] public float HalfBeatNodeRadius = 3f;
    [Export] public Color BorderColor = new(1f, 1f, 1f, 0.35f);
    [Export] public Color EmptyBeatColor = new(1f, 1f, 1f, 0.4f);
    [Export] public Color ComboFlashColor = new(0.35f, 0.95f, 0.45f, 0.7f);
    [Export] public float ComboFlashDuration = 0.35f;

    private GameManager _gameManager = null!;
    private PlayerCombat _combat = null!;
    private readonly SheetMusic?[] _currentSheets = new SheetMusic?[SheetMusicPreset.SlotCount];
    private float _flashAlpha;
    private int _flashSlotIndex = -1;
    private Tween? _flashTween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _combat = GetNode<PlayerCombat>("%Combat");

        _gameManager.LeftElementChanged += OnLoadoutChanged;
        _gameManager.RightElementChanged += OnLoadoutChanged;
        _combat.ComboMatched += OnComboMatched;
        Refresh();
    }

    public override void _ExitTree()
    {
        _gameManager.LeftElementChanged -= OnLoadoutChanged;
        _gameManager.RightElementChanged -= OnLoadoutChanged;
        _combat.ComboMatched -= OnComboMatched;
    }

    private void OnLoadoutChanged(string elementId) => Refresh();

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
        var preset = SheetMusicLibrary.Find(_gameManager.LeftElementId, _gameManager.RightElementId);
        for (int i = 0; i < _currentSheets.Length; i++)
            _currentSheets[i] = preset?.Slots[i];

        QueueRedraw();
    }

    public override void _Draw()
    {
        for (int i = 0; i < SheetMusicPreset.SlotCount; i++)
        {
            Vector2 origin = new(i * (SlotSize + SlotGap), 0);

            if (_flashAlpha > 0f && i == _flashSlotIndex)
            {
                Color flash = ComboFlashColor with { A = ComboFlashColor.A * _flashAlpha };
                DrawRect(new Rect2(origin, new Vector2(SlotSize, SlotSize)), flash, true);
            }

            DrawRect(new Rect2(origin, new Vector2(SlotSize, SlotSize)), BorderColor, false, 1.5f);
            DrawSlotDiamond(origin + new Vector2(SlotSize, SlotSize) / 2f, _currentSheets[i]);
        }
    }

    private void DrawSlotDiamond(Vector2 center, SheetMusic? sheet)
    {
        Vector2[] corners = DiamondGeometry.BuildCorners(center, DiamondRadius);

        for (int i = 0; i < corners.Length; i++)
            DrawLine(corners[i], corners[(i + 1) % corners.Length], BorderColor, 1.5f);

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

            DrawLine(PositionForIndex(corners, i), PositionForIndex(corners, i + 1), ElementColor.For(from.ElementId), NodeRadius);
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
            DrawArc(position, radius, 0f, Mathf.Tau, 16, EmptyBeatColor, 1.5f);
        else
            DrawCircle(position, radius, ElementColor.For(beat.ElementId));
    }
}
