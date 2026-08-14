using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 산탄총 전용 잔탄/재장전 HUD(2026-08-14 사용자 요청: "산탄총에서만 특수 UI") —
/// 다른 무기가 장착돼 있으면 아무 것도 안 그린다. 조준선(Reticle, 화면 정중앙) 왼쪽에
/// 삼각형 아이콘을 세로로 나열해 잔탄(최대 ShotgunMaxAmmo, 기본 10발)을 보여주고,
/// 재장전 중이면 조준선 위쪽에 "reloading..." 텍스트와 그 위에 남은 시간을 보여주는
/// 진행 바를 그린다.
///
/// 삼각형은 폰트 글리프("▷") 대신 DrawColoredPolygon으로 직접 그린다(2026-08-14
/// 재수정 — 글리프는 얇은 외곽선이라 남은 탄/소진 탄 구분이 잘 안 보인다는 피드백) —
/// 남은 탄은 안쪽을 색으로 꽉 채우고, 소진한 탄은 테두리만 남겨서 한눈에 구분되게 한다.
///
/// PlayerCombat.ShotgunAmmo/IsShotgunReloading 등을 매 프레임 폴링한다 — 재장전은
/// 신호 없이 시간이 지나 스스로 끝나므로(AmmoMagazine, 완료 시각을 지났을 때 지연
/// 적용) RhythmRing/BuffBar와 같은 방식으로 계속 다시 그린다.
///
/// 아이콘은 위쪽(index 0)부터 소진된다(2026-08-14 재수정: "탄 아이콘은 위에서부터
/// 사용하게"). "지뢰탄" 콤보로 다음 한 발이 충전돼 있으면(IsShotgunMineCharged)
/// 그 "다음 한 발"에 해당하는 아이콘(채워진 범위의 맨 위, index maxAmmo-ammo)만
/// 빨간색으로 칠해서 어떤 발이 지뢰로 나갈지 미리 보여준다.
///
/// 산탄 난사가 끝나면 "과열" 재장전이 걸리는데(IsShotgunOverheated, 2026-08-14
/// 사용자 요청) 그동안 잔탄 아이콘 왼쪽에 위로 피어오르는 연기 이펙트를 그린다 —
/// Tween 없이 Time.GetTicksMsec() 기반 순수 수학으로 매 프레임 다시 계산해서
/// 그리는, BurningFlickerColor와 같은 방식의 장식 효과.
/// </summary>
public partial class AmmoHud : Control
{
    private const string ShotgunWeaponId = "shotgun";

    [Export] public float AmmoIconWidth = 12f;
    [Export] public float AmmoIconHeight = 12f;
    [Export] public float AmmoIconSpacing = 16f;
    /// <summary>조준선 중심에서 아이콘 오른쪽 끝까지의 거리(px) — 클수록 아이콘 전체가
    /// 왼쪽으로 이동한다(2026-08-14 재수정: "아이콘 전체적으로 조금 왼쪽으로").</summary>
    [Export] public float AmmoIconOffsetX = 70f;
    [Export] public Color AmmoIconColor = new(1f, 1f, 1f, 0.9f);
    [Export] public Color AmmoIconEmptyColor = new(1f, 1f, 1f, 0.4f);
    [Export] public float AmmoIconEmptyOutlineWidth = 1.5f;
    [Export] public Color AmmoIconMineColor = new(0.9f, 0.15f, 0.15f, 1f);
    /// <summary>산탄 난사 중 잔탄 아이콘이 왕복하는 두 불꽃색과 깜빡이는 속도
    /// (2026-08-14 사용자 요청: "왼쪽의 잔탄 아이콘도 불타는 듯하게") — Projectile의
    /// 불타는 탄 이펙트와 같은 색감.</summary>
    [Export] public Color AmmoIconBurningColorA = new(1f, 0.5f, 0.08f, 1f);
    [Export] public Color AmmoIconBurningColorB = new(1f, 0.82f, 0.25f, 1f);
    [Export] public float AmmoIconBurningFlickerHz = 4f;

    /// <summary>산탄 강화 단계(1~3강)에 비례해 잔탄 아이콘 "주변"에 그리는 불씨 오라
    /// (2026-08-14 사용자 요청, 정정: "탄 주변 아니야. 잔탄 아이콘 주변이야" → 재수정:
    /// "주위를 도는 느낌이 아니라 위로 솟는 느낌으로" + "강화 단계에 따라 강도
    /// 다르게") — 아이콘 자체 색(채워짐/지뢰/난사 불꽃)은 전혀 안 건드리고, 그
    /// 중심에서 위로 피어올랐다 옅어지며 사라지는 작은 불씨를 그린다(DrawSmokeEffect와
    /// 같은 위상 순환 방식). 단계가 오를수록 개수뿐 아니라 치솟는 높이/크기/불투명도/
    /// 순환 속도가 전부 같이 커져서 "강도"가 눈에 띄게 달라진다.</summary>
    [Export] public Color BoostAuraColorA = new(1f, 0.4f, 0.05f, 1f);
    [Export] public Color BoostAuraColorB = new(1f, 0.85f, 0.25f, 1f);
    [Export] public float BoostAuraRiseHeight = 12f;
    [Export] public float BoostAuraRiseHeightPerTier = 5f;
    [Export] public float BoostAuraSwayAmount = 2.5f;
    [Export] public float BoostAuraCycleSeconds = 1.0f;
    /// <summary>단계 하나당 순환 주기가 이 비율만큼 빨라진다(예: 0.18이면 2강은
    /// 3강은 더) — 높은 단계일수록 더 급박하게 타오르는 느낌.</summary>
    [Export] public float BoostAuraCycleSpeedPerTier = 0.18f;
    [Export] public float BoostAuraEmberRadius = 1.8f;
    [Export] public float BoostAuraEmberRadiusPerTier = 0.6f;
    [Export] public float BoostAuraAlphaBase = 0.55f;
    [Export] public float BoostAuraAlphaPerTier = 0.15f;

    /// <summary>과열 재장전 중 잔탄 아이콘 옆에 그리는 연기 이펙트(2026-08-14 사용자
    /// 요청) — 잔탄 아이콘 왼쪽 끝에서 이만큼 더 떨어진 자리에서 시작해 위로
    /// 피어오른다. 크기/불투명도/개수를 한 번 더 키웠다(2026-08-14 재수정: "연기
    /// 이펙트 좀더 잘 보이게").</summary>
    [Export] public float SmokeOffsetX = 18f;
    [Export] public float SmokeRiseHeight = 60f;
    [Export] public float SmokeSwayAmount = 6f;
    [Export] public float SmokePuffMinRadius = 5f;
    [Export] public float SmokePuffMaxRadius = 16f;
    [Export] public float SmokeMaxAlpha = 0.65f;
    [Export] public Color SmokeColor = new(0.5f, 0.5f, 0.5f, 1f);
    [Export] public int SmokePuffCount = 6;
    [Export] public float SmokeCycleSeconds = 1.6f;

    [Export] public float ReloadTextOffsetY = 40f;
    [Export] public float ReloadBarOffsetY = 58f;
    [Export] public float ReloadBarWidth = 90f;
    [Export] public float ReloadBarHeight = 6f;
    [Export] public int ReloadFontSize = 16;
    [Export] public Color ReloadTextColor = Colors.White;
    [Export] public Color ReloadBarBackgroundColor = new(1f, 1f, 1f, 0.2f);
    [Export] public Color ReloadBarFillColor = new(0.95f, 0.85f, 0.3f, 1f);

    private GameManager _gameManager = null!;
    private PlayerCombat _combat = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _combat = GetNode<PlayerCombat>("%Combat");
    }

    public override void _Process(double delta)
    {
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (_gameManager.EquippedWeaponId != ShotgunWeaponId)
            return;

        Vector2 center = Size / 2f;
        DrawAmmoIcons(center);

        if (_combat.IsShotgunOverheated)
            DrawSmokeEffect(center);

        if (_combat.IsShotgunReloading)
            DrawReloadIndicator(center);
    }

    /// <summary>조준선 왼쪽에 삼각형 아이콘을 세로로 나열 — 남은 탄은 안쪽을 색으로
    /// 꽉 채우고, 소진한 탄은 테두리만 그려서 "최대 몇 발 중 몇 발 남았는지"가
    /// 한눈에 구분되게 한다. 위쪽(index 0)부터 소진되도록(2026-08-14 재수정: "탄
    /// 아이콘은 위에서부터 사용하게") 채워진 범위를 [maxAmmo-ammo, maxAmmo-1]로
    /// 둔다 — 다음 발사될 탄은 그 채워진 범위의 맨 위(index maxAmmo-ammo)라
    /// 지뢰탄이 충전돼 있으면 그 한 칸만 빨간색으로 칠한다(지뢰탄 표시가 난사
    /// 불타는 색보다 우선). 산탄 난사가 활성 상태면 나머지 채워진 칸은 전부
    /// 불타는 듯 깜빡이는 색으로 칠한다(2026-08-14 사용자 요청).</summary>
    private void DrawAmmoIcons(Vector2 center)
    {
        int ammo = _combat.ShotgunAmmo;
        int maxAmmo = _combat.ShotgunMaxAmmo;
        if (maxAmmo <= 0)
            return;

        bool mineCharged = _combat.IsShotgunMineCharged;
        int boostTier = _combat.ShotgunBoostTier;
        int firstFilledIndex = maxAmmo - ammo;
        Color filledColor = _combat.IsShotgunSprayActive ? BurningFlickerColor() : AmmoIconColor;

        float left = center.X - AmmoIconOffsetX - AmmoIconWidth;
        float top = center.Y - (maxAmmo - 1) * AmmoIconSpacing / 2f;

        for (int i = 0; i < maxAmmo; i++)
        {
            float y = top + i * AmmoIconSpacing;
            Vector2[] triangle =
            {
                new(left, y - AmmoIconHeight / 2f),
                new(left, y + AmmoIconHeight / 2f),
                new(left + AmmoIconWidth, y),
            };

            if (i >= firstFilledIndex)
            {
                Color color = mineCharged && i == firstFilledIndex ? AmmoIconMineColor : filledColor;
                DrawColoredPolygon(triangle, color);
                if (boostTier > 0)
                    DrawBoostAura(new Vector2(left + AmmoIconWidth / 2f, y), boostTier, i);
            }
            else
            {
                Vector2[] outline = { triangle[0], triangle[1], triangle[2], triangle[0] };
                DrawPolyline(outline, AmmoIconEmptyColor, AmmoIconEmptyOutlineWidth);
            }
        }
    }

    /// <summary>탄 아이콘 하나의 중심에서 위로 피어올랐다 옅어지며 사라지는 작은
    /// 불씨들 — 아이콘 자체(색/모양)는 전혀 안 건드리고 그 "주변"에만 그린다
    /// (2026-08-14 사용자 요청). DrawSmokeEffect와 같은 위상 순환(phase 0→1이
    /// 한 번 솟았다 사라지는 한 주기) 방식이되, 색은 위로 갈수록 A(진한 주황)에서
    /// B(밝은 노랑)로 바뀌고 커졌다가 옅어지는 대신 작아지며 사라지게 해서 "솟아
    /// 오르는 불씨" 느낌을 낸다. 개수/치솟는 높이/크기/불투명도/순환 속도가 전부
    /// 강화 단계(1~3강)에 비례해서 커져 단계별 "강도" 차이가 뚜렷하게 보인다.
    /// iconIndex를 위상에 섞어 세로로 나열된 아이콘들이 전부 같은 박자로 솟지
    /// 않게 어긋내둔다.</summary>
    private void DrawBoostAura(Vector2 iconCenter, int tier, int iconIndex)
    {
        int emberCount = tier + 1; // 1강=2개, 2강=3개, 3강=4개.
        float riseHeight = BoostAuraRiseHeight + tier * BoostAuraRiseHeightPerTier;
        float emberRadius = BoostAuraEmberRadius + tier * BoostAuraEmberRadiusPerTier;
        float alphaScale = Mathf.Min(1f, BoostAuraAlphaBase + tier * BoostAuraAlphaPerTier);
        double cycleSeconds = BoostAuraCycleSeconds / (1.0 + (tier - 1) * BoostAuraCycleSpeedPerTier);
        double now = Time.GetTicksMsec() / 1000.0;

        for (int i = 0; i < emberCount; i++)
        {
            float phase = (float)((now / cycleSeconds + (double)i / emberCount + iconIndex * 0.13) % 1.0);
            float y = -phase * riseHeight;
            float xJitter = Mathf.Sin(phase * Mathf.Tau * 2f + i + iconIndex) * BoostAuraSwayAmount;
            float radius = Mathf.Lerp(emberRadius, emberRadius * 0.35f, phase);
            Color color = BoostAuraColorA.Lerp(BoostAuraColorB, phase) with { A = (1f - phase) * alphaScale };
            DrawCircle(iconCenter + new Vector2(xJitter, y), radius, color);
        }
    }

    /// <summary>두 불꽃색 사이를 사인파로 왕복하는 색 — 실제 경과 시간(Time.GetTicksMsec)
    /// 기준이라 게임 일시정지 여부와 무관하게 항상 계속 깜빡인다(장식 효과라 리듬
    /// 타이밍과 맞출 필요가 없음, Projectile의 불타는 탄 Tween과 같은 느낌).</summary>
    private Color BurningFlickerColor()
    {
        double phase = Time.GetTicksMsec() / 1000.0 * AmmoIconBurningFlickerHz;
        float t = (float)(System.Math.Sin(phase * Mathf.Tau) * 0.5 + 0.5);
        return AmmoIconBurningColorA.Lerp(AmmoIconBurningColorB, t);
    }

    /// <summary>잔탄 아이콘 왼쪽에서 위로 피어오르는 연기 뭉치 여러 개 — 각각
    /// SmokeCycleSeconds 주기로 위치를 리셋하고 반복한다(phase가 0→1일 때 위로
    /// 이동+커짐+옅어짐). i마다 시작 위상을 어긋나게 둬서(i/SmokePuffCount) 뭉치들이
    /// 겹치지 않고 순차적으로 피어오르는 것처럼 보이게 한다.</summary>
    private void DrawSmokeEffect(Vector2 center)
    {
        float ammoLeft = center.X - AmmoIconOffsetX - AmmoIconWidth;
        Vector2 origin = new(ammoLeft - SmokeOffsetX, center.Y);

        double now = Time.GetTicksMsec() / 1000.0;
        for (int i = 0; i < SmokePuffCount; i++)
        {
            float phase = (float)((now / SmokeCycleSeconds + (double)i / SmokePuffCount) % 1.0);
            float y = -phase * SmokeRiseHeight;
            float xJitter = Mathf.Sin(phase * Mathf.Tau * 2f + i) * SmokeSwayAmount;
            float radius = Mathf.Lerp(SmokePuffMinRadius, SmokePuffMaxRadius, phase);
            float alpha = (1f - phase) * SmokeMaxAlpha;
            Vector2 pos = origin + new Vector2(xJitter, y);
            DrawCircle(pos, radius, SmokeColor with { A = alpha });
        }
    }

    /// <summary>조준선 위쪽에 "reloading..." 텍스트와 그 위에 남은 재장전 시간을
    /// 보여주는 바 — 바는 재장전이 막 시작했을 때 꽉 찼다가 끝날수록 줄어든다.</summary>
    private void DrawReloadIndicator(Vector2 center)
    {
        const string label = "reloading...";
        Font font = ThemeDB.FallbackFont;
        Vector2 textSize = font.GetStringSize(label, HorizontalAlignment.Left, -1f, ReloadFontSize);
        Vector2 textPos = new(center.X - textSize.X / 2f, center.Y - ReloadTextOffsetY);
        DrawString(font, textPos, label, HorizontalAlignment.Left, -1f, ReloadFontSize, ReloadTextColor);

        Vector2 barOrigin = new(center.X - ReloadBarWidth / 2f, center.Y - ReloadBarOffsetY);
        DrawRect(new Rect2(barOrigin, new Vector2(ReloadBarWidth, ReloadBarHeight)), ReloadBarBackgroundColor, true);

        float filledWidth = ReloadBarWidth * (float)_combat.ShotgunReloadRemainingRatio;
        if (filledWidth > 0f)
            DrawRect(new Rect2(barOrigin, new Vector2(filledWidth, ReloadBarHeight)), ReloadBarFillColor, true);
    }
}
