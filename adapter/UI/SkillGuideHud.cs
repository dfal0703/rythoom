using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 악보(SheetMusicPanel) 오른편의 "스킬 가이드 F1" 안내 문구 + F1을 누르고 있는
/// 동안만 뜨는 반투명 스킬 가이드 오버레이. 내용은 지금 장착한 무기의 악보
/// (WeaponSheetMusicLibrary)에 등록된 콤보 스킬 설명(SkillDescriptions)이다
/// (2026-08-18 사용자 요청: "스킬 가이드의 내용은, 각 악보 스킬들의 설명이야.
/// 그럼 무기가 바꿀때마다 설명이 바뀌어야겠지?") — 캐싱 없이 _Draw 시점마다
/// GameManager.EquippedWeaponId를 다시 읽으므로(F1을 누르고 있을 때만 그려지니
/// 비용도 무시할 만함), 무기를 바꾼 뒤 다시 F1을 누르면 항상 최신 무기 기준으로
/// 보인다.
///
/// 예전엔 여기(F1)에 조작키 요약(WASD/클릭/R/F 등)도 같이 있었는데, 사용자 요청으로
/// 메뉴(ESC → 일시정지 → "키 가이드")로 옮겼다(KeyGuidePanel 참고) — 이제 F1은
/// 순수하게 "지금 이 무기로 뭘 할 수 있는지"만 보여준다.
///
/// PauseMenu와 달리 게임을 일시정지하지 않고 입력도 가로채지 않아서 "다른 행동
/// 가능"(사용자 지정) — 이동/공격/상호작용이 평소처럼 계속 된다. 토글이 아니라
/// F1을 누르고 있는 동안만 보이다가 떼는 순간 즉시 사라진다.
/// </summary>
public partial class SkillGuideHud : Control
{
    [Export] public Vector2 HintPosition = new(294f, 78f);
    [Export] public int HintFontSize = 13;
    [Export] public Color HintColor = new(1f, 1f, 1f, 0.6f);

    [Export] public Color OverlayColor = new(0f, 0f, 0f, 0.75f);
    [Export] public int TitleFontSize = 26;
    [Export] public int BodyFontSize = 17;
    [Export] public float LineGap = 12f;
    [Export] public float SkillGap = 8f;
    [Export] public Color TitleColor = new(1f, 0.85f, 0.25f, 1f);
    [Export] public Color BodyColor = Colors.White;

    private GameManager _gameManager = null!;
    private bool _guideVisible;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Keycode: Key.F1 } key)
            return;

        if (key.Pressed == _guideVisible)
            return; // Echo(키 반복)는 이미 같은 상태라 자연히 무시됨.

        _guideVisible = key.Pressed;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawString(ThemeDB.FallbackFont, HintPosition, "스킬 가이드 F1", HorizontalAlignment.Left, -1f, HintFontSize, HintColor);

        if (!_guideVisible)
            return;

        DrawRect(new Rect2(Vector2.Zero, Size), OverlayColor, true);
        DrawGuideText();
    }

    /// <summary>2026-08-18 사용자 요청: "전탄 보유 중으로부터, 모든 탄 4초 안에
    /// 사용시, 난사처럼 과열 걸려서 재장전 시간 2배 걸리게 해줘. 스킬 가이드에
    /// 추가해주고." → 재수정: "과열 시간 3초로 줄여" — 콤보 악보처럼 등록된 스킬은
    /// 아니지만, 탄약 시스템이 있는 무기(MaxAmmo > 0, 지금은 산탄총뿐)라면 항상
    /// 적용되는 무기 특성이라 콤보 목록 맨 아래에 한 줄 더 붙인다
    /// (AmmoMagazine.TryConsume 참고 — 실제 3초/2배 수치도 여기서 그대로 가져옴).</summary>
    private const string OverheatGuideLine = "전탄 상태에서 3초 안에 모두 쏘면 총이 과열돼 재장전 시간이 2배가 돼.";

    private void DrawGuideText()
    {
        Font font = ThemeDB.FallbackFont;
        string weaponId = _gameManager.EquippedWeaponId ?? "";
        bool hasWeapon = _gameManager.TryGetWeapon(weaponId, out var weapon);
        string weaponName = hasWeapon ? weapon.DisplayName : weaponId;
        string title = string.IsNullOrEmpty(weaponName) ? "스킬 가이드" : $"스킬 가이드 — {weaponName}";

        List<string> lines = BuildSkillLines(weaponId);
        if (hasWeapon && weapon.MaxAmmo > 0)
            lines.Add(OverheatGuideLine);

        Vector2 titleSize = font.GetStringSize(title, HorizontalAlignment.Left, -1f, TitleFontSize);
        var lineSizes = new Vector2[lines.Count];
        float totalHeight = titleSize.Y + LineGap * 2f;
        for (int i = 0; i < lines.Count; i++)
        {
            lineSizes[i] = font.GetStringSize(lines[i], HorizontalAlignment.Left, -1f, BodyFontSize);
            totalHeight += lineSizes[i].Y + SkillGap;
        }

        Vector2 center = Size / 2f;
        float y = center.Y - totalHeight / 2f;

        y += titleSize.Y;
        DrawString(font, new Vector2(center.X - titleSize.X / 2f, y), title, HorizontalAlignment.Left, -1f, TitleFontSize, TitleColor);
        y += LineGap * 2f;

        for (int i = 0; i < lines.Count; i++)
        {
            y += lineSizes[i].Y;
            DrawString(font, new Vector2(center.X - lineSizes[i].X / 2f, y), lines[i], HorizontalAlignment.Left, -1f, BodyFontSize, BodyColor);
            y += SkillGap;
        }
    }

    /// <summary>지금 장착 무기의 악보 슬롯 중 비어있지 않은 것만 골라 설명 문구로
    /// 바꾼다. 등록된 콤보가 하나도 없는 무기(대부분의 무기가 아직 그렇다)는
    /// 안내 문구 한 줄로 대체한다.</summary>
    private static List<string> BuildSkillLines(string weaponId)
    {
        var lines = new List<string>();
        var preset = WeaponSheetMusicLibrary.Find(weaponId);
        if (preset is null)
        {
            lines.Add("장착된 무기가 없습니다.");
            return lines;
        }

        foreach (var sheet in preset.Slots)
        {
            if (sheet.IsEmpty)
                continue;
            lines.Add(SkillDescriptions.Find(sheet.SkillId) ?? sheet.SkillId);
        }

        if (lines.Count == 0)
            lines.Add("이 무기는 아직 등록된 콤보 스킬이 없습니다.");

        return lines;
    }
}
