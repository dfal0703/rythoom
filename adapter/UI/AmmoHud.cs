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

    /// <summary>산탄 강화 단계(1~3강)일 때 잔탄 탄창 전체를 감싸는 불꽃 하나
    /// (2026-08-14 사용자 요청, 여러 차례 재수정을 거쳐 최종 변경 — 개별 불씨
    /// 입자를 아무리 키우고 늘려도 "효과가 약해 보인다"는 피드백을 받아, 아이콘
    /// 하나하나가 아니라 남은 탄 전체(탄창)를 감싸는 큰 불꽃 실루엣 하나로
    /// 바꿨다) — 아이콘 자체 색은 전혀 안 건드리고, 그 뒤에 별개 폴리곤으로
    /// 그린다. 남은 탄 스택의 맨 아래를 기저로 삼아 스택 전체 높이 + 단계별
    /// 여분 높이만큼 위로 솟은 불꽃 실루엣을 그린다(DrawMagazineFlame 참고) —
    /// 단계가 오를수록 폭/높이/불투명도뿐 아니라 겹쳐 그리는 불꽃 가닥 수(1강=1,
    /// 2강=2, 3강=3)까지 늘어나 "작은 봉화"에서 "큰 화톳불"로 커지는 느낌을 낸다.</summary>
    [Export] public Color BoostFlameColorBase = new(0.95f, 0.25f, 0.03f, 0.85f);
    [Export] public Color BoostFlameColorTip = new(1f, 0.88f, 0.3f, 0.95f);
    [Export] public float BoostFlameWidth = 16f;
    [Export] public float BoostFlameWidthPerTier = 6f;
    /// <summary>탄 스택 맨 위(가장 위 남은 탄) 위로 불꽃이 추가로 더 솟아오르는
    /// 높이 — 여기에 스택 자체 높이가 더해져 불꽃의 최종 높이가 된다.</summary>
    [Export] public float BoostFlameExtraHeight = 10f;
    [Export] public float BoostFlameExtraHeightPerTier = 9f;
    /// <summary>불꽃 몸통 중간이 좌우로 흔들리는 폭(px) — 기저/끝은 항상 고정이고
    /// 중간이 가장 많이 흔들린다(DrawFlameLick의 bump 함수).</summary>
    [Export] public float BoostFlameWaveAmplitude = 3.5f;
    [Export] public float BoostFlameWaveSpeed = 5f;
    [Export] public float BoostFlameWaveFreq = 2.6f;
    /// <summary>강화 단계가 올라 불꽃 가닥이 여러 개가 될 때 가닥 사이 가로 간격(px).</summary>
    [Export] public float BoostFlameLickSpacing = 7f;
    [Export] public float BoostAuraAlphaBase = 0.6f;
    [Export] public float BoostAuraAlphaPerTier = 0.15f;

    /// <summary>불꽃 실루엣 가장자리 전체에서 계속 떨어져 나와 위로 흩날리다
    /// 사라지는 작은 불똥(2026-08-14 사용자 요청: "불꽃 주위에 자연스럽게 불똥
    /// 추가해보자" → 재수정: "거의 안 나와서 티가 안나. 위에서만 발생하지 말고
    /// 실루엣 주변에서 나게 하고, 개수도 더 늘려줘") — 상단 40~90% 구간에서만
    /// 태어나던 것을 실루엣 전체 높이(0~100%)의 좌/우 가장자리를 번갈아 따라
    /// 태어나도록 바꿨고, 개수/크기도 눈에 띄게 키웠다.</summary>
    [Export] public Color BoostEmberColorA = new(1f, 0.5f, 0.08f, 1f);
    [Export] public Color BoostEmberColorB = new(1f, 0.85f, 0.3f, 1f);
    [Export] public float BoostEmberRadius = 1.5f;
    [Export] public float BoostEmberRadiusPerTier = 0.35f;
    [Export] public float BoostEmberRiseHeight = 14f;
    [Export] public float BoostEmberRiseHeightPerTier = 6f;
    [Export] public float BoostEmberSwayAmount = 3f;
    [Export] public float BoostEmberCycleSeconds = 1.1f;
    /// <summary>불똥이 태어나는 자리가 실루엣 가장자리에서 좀 더 벗어나 보이도록
    /// 더하는 여유(px) — 0이면 정확히 가장자리 선 위에서만 태어난다.</summary>
    [Export] public float BoostEmberEdgeMargin = 1.5f;

    /// <summary>불꽃 실루엣의 폭 비율 제어점 — (높이 비율 0~1, 그 높이에서의 반폭
    /// 비율). 기저(0.0)는 어느 정도 폭이 있다가 살짝 위(0.15)에서 가장 넓어지고
    /// (몸통), 끝(1.0)은 0으로 좁아져 뾰족하게 마무리된다 — 전형적인 촛불/횃불
    /// 실루엣 프로파일.</summary>
    private static readonly (float Hi, float WidthRatio)[] FlameProfile =
    {
        (0.00f, 0.55f),
        (0.15f, 0.90f),
        (0.35f, 0.72f),
        (0.60f, 0.46f),
        (0.82f, 0.20f),
        (1.00f, 0.00f),
    };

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

    // 2026-08-18 사용자 요청: "reloading 문구 조금만 위로 올려줘"(40→48) → 재수정:
    // "리로딩 문구 위로 올리고, 바도 같이 자연스럽게 올려줘.지금 겹쳐있어" — 텍스트
    // baseline(48)에서 바 상단(58)까지 겨우 10px라, 16pt 텍스트가 baseline 위로
    // 솟는 높이(약 20px)보다 좁아서 바가 글자 중간을 파고들었다. 텍스트를 더
    // 위로(48→62) 올리고, 바는 텍스트 위로 확실히 떨어지도록 더 멀리(58→84,
    // 텍스트와 22px 간격) 같이 올렸다.
    [Export] public float ReloadTextOffsetY = 62f;
    [Export] public float ReloadBarOffsetY = 84f;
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

        // 개별 아이콘보다 먼저 그려서 아이콘들이 불꽃 위에 겹쳐 보이게 한다 —
        // 남은 탄이 아니라 탄창 전체(index 0~maxAmmo-1)를 감싸는 불꽃 하나
        // (2026-08-14 사용자 요청: "남은 탄환에만 적용되는게 아닌, 전체 탄환에
        // 적용되게 해줘" — 강화 버프는 탄약 개수와 무관하게 켜져 있으므로 탄이
        // 얼마나 남았든 항상 탄창 전체 길이만큼 불꽃이 감싼다).
        if (boostTier > 0)
        {
            float stackTopY = top - AmmoIconHeight / 2f;
            float stackBottomY = top + (maxAmmo - 1) * AmmoIconSpacing + AmmoIconHeight / 2f;
            Vector2 basePos = new(left + AmmoIconWidth / 2f, stackBottomY);
            DrawMagazineFlame(basePos, stackBottomY - stackTopY, boostTier);
        }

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
            }
            else
            {
                Vector2[] outline = { triangle[0], triangle[1], triangle[2], triangle[0] };
                DrawPolyline(outline, AmmoIconEmptyColor, AmmoIconEmptyOutlineWidth);
            }
        }
    }

    /// <summary>남은 탄 스택 맨 아래(basePos)를 기저로 삼아, 스택 전체 높이
    /// (stackHeight) + 단계별 여분 높이만큼 위로 솟는 불꽃을 그린다. 단계가
    /// 오를수록 불꽃 가닥 수(1강=1, 2강=2, 3강=3)도 늘어 옆으로 살짝 퍼진
    /// "화톳불" 모양이 된다 — 가닥마다 서로 다른 위상을 써서 따로따로
    /// 일렁인다.</summary>
    private void DrawMagazineFlame(Vector2 basePos, float stackHeight, int tier)
    {
        int lickCount = tier; // 1강=1가닥, 2강=2가닥, 3강=3가닥.
        float width = BoostFlameWidth + tier * BoostFlameWidthPerTier;
        float height = stackHeight + BoostFlameExtraHeight + tier * BoostFlameExtraHeightPerTier;
        float alphaIntensity = Mathf.Min(1f, BoostAuraAlphaBase + tier * BoostAuraAlphaPerTier);
        double now = Time.GetTicksMsec() / 1000.0;

        for (int lick = 0; lick < lickCount; lick++)
        {
            float offsetX = (lick - (lickCount - 1) / 2f) * BoostFlameLickSpacing;
            double phaseSeed = lick * 2.3;
            // 가닥 전체 높이도 살짝 숨쉬듯 흔들어서(기둥이 순간마다 조금씩 더
            // 솟았다 가라앉았다 함) 정적인 실루엣이 아니라 살아있는 불꽃처럼
            // 보이게 한다 — sway와 다른 배속을 써서 서로 안 겹친다.
            float breathe = 1f + Flicker(now * BoostFlameWaveSpeed * 0.55 + phaseSeed * 1.7) * 0.1f;
            DrawFlameLick(basePos + new Vector2(offsetX, 0f),
                height * (1f - lick * 0.1f) * breathe, width * (1f - lick * 0.12f),
                now, phaseSeed, alphaIntensity, BoostFlameColorBase, BoostFlameColorTip);
        }

        DrawEmbers(basePos, height, width, tier, now);
    }

    /// <summary>불꽃 실루엣의 폭 비율(FlameProfile)을 hi(0~1) 임의 지점에 대해
    /// 선형보간으로 구한다 — DrawEmbers가 "실루엣 가장자리"를 정확히 따라
    /// 불똥을 태어나게 하는 데 쓴다(제어점 사이는 폴리곤도 곡선으로 그리지만,
    /// 불똥 스폰 위치 계산은 이 정도 근사로 충분하다).</summary>
    private static float FlameWidthRatioAt(float hi)
    {
        for (int i = 0; i < FlameProfile.Length - 1; i++)
        {
            var (hiA, ratioA) = FlameProfile[i];
            var (hiB, ratioB) = FlameProfile[i + 1];
            if (hi <= hiB || i == FlameProfile.Length - 2)
            {
                float t = Mathf.Clamp((hi - hiA) / Mathf.Max(hiB - hiA, 0.0001f), 0f, 1f);
                return Mathf.Lerp(ratioA, ratioB, t);
            }
        }
        return 0f;
    }

    /// <summary>불꽃 실루엣 가장자리 전체(기저~끝, 좌/우 번갈아)에서 태어나 위로
    /// 계속 흩날리며 옅어지다 사라지고, 다시 처음부터 반복한다(DrawSmokeEffect와
    /// 같은 위상 순환 방식) — 불꽃 자체의 흔들림과는 별개로 독립 흔들려서
    /// 살아있는 불에서 튀는 것처럼 보이게 한다(2026-08-14 재수정: "위에서만
    /// 발생하지 말고 실루엣 주변에서 나게 하고, 개수도 더 늘려줘" — 태어나는
    /// 위치를 상단 40~90%에서 실루엣 전체(0~100%) 가장자리로 넓혔다). 개수/
    /// 치솟는 높이/크기가 강화 단계에 비례해서 커진다.</summary>
    private void DrawEmbers(Vector2 basePos, float flameHeight, float flameWidth, int tier, double now)
    {
        int emberCount = 6 + tier * 4; // 1강=10개, 2강=14개, 3강=18개.
        float riseHeight = BoostEmberRiseHeight + tier * BoostEmberRiseHeightPerTier;
        float radius = BoostEmberRadius + tier * BoostEmberRadiusPerTier;
        float alphaScale = Mathf.Min(1f, BoostAuraAlphaBase + tier * BoostAuraAlphaPerTier);

        for (int i = 0; i < emberCount; i++)
        {
            double phaseSeed = i * 1.9;
            float phase = (float)((now / BoostEmberCycleSeconds + (double)i / emberCount) % 1.0);

            // 실루엣 전체 높이(0~100%)를 따라 좌/우 가장자리를 번갈아 태어난다 —
            // 황금비로 i마다 다른 hi 위치에 고르게 흩어지게 한다.
            float spawnHi = (float)((i * 0.618) % 1.0);
            float edgeHalfWidth = flameWidth * 0.5f * FlameWidthRatioAt(spawnHi);
            float side = (i % 2 == 0) ? 1f : -1f;
            float spawnX = side * (edgeHalfWidth + BoostEmberEdgeMargin);
            Vector2 spawn = basePos + new Vector2(spawnX, -spawnHi * flameHeight);

            float xJitter = Flicker(now * 1.6 + phaseSeed + phase * 3f) * BoostEmberSwayAmount;
            Vector2 offset = new(xJitter, -phase * riseHeight);

            float r = Mathf.Lerp(radius, radius * 0.3f, phase);
            Color color = BoostEmberColorA.Lerp(BoostEmberColorB, phase) with { A = (1f - phase) * alphaScale };
            DrawCircle(spawn + offset, r, color);
        }
    }

    /// <summary>서로 배수 관계가 아닌 세 개의 사인파를 더한 값(대략 -1~1) — 단일
    /// 사인파는 기계적으로 규칙적으로 보여서, 실제 불꽃처럼 불규칙하게 일렁이는
    /// flicker를 노이즈 텍스처 없이 흉내내는 흔한 방법이다.</summary>
    private static float Flicker(double t) => (float)(
        System.Math.Sin(t * 1.0) * 0.5 +
        System.Math.Sin(t * 1.7 + 1.7) * 0.3 +
        System.Math.Sin(t * 2.9 + 0.4) * 0.2);

    /// <summary>제어점 사이를 직선으로 잇는 대신 곡선(Catmull-Rom)으로 채워 넣을
    /// 구간당 세부 분할 수 — 클수록 더 매끄럽다(2026-08-14 재수정: "조금만 더
    /// 자연스럽게" → 속불 레이어는 과했다는 피드백으로 되돌리고, 대신 각진 직선
    /// 윤곽선 자체를 곡선으로 부드럽게 하는 쪽으로 바꿨다).</summary>
    private const int FlameCurveSegments = 5;

    /// <summary>Catmull-Rom 스플라인 — p1→p2 구간을 t(0~1)로 보간, 앞뒤 점(p0,p3)으로
    /// 접선을 잡아서 직선 연결과 달리 각 제어점에서 부드럽게 꺾인다.</summary>
    private static Vector2 CatmullRom(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float t2 = t * t;
        float t3 = t2 * t;
        return 0.5f * (
            2f * p1 +
            (-p0 + p2) * t +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * t2 +
            (-p0 + 3f * p1 - 3f * p2 + p3) * t3);
    }

    /// <summary>제어점 몇 개(controlPoints)와 각 점에 대응하는 색 보간용 값
    /// (controlHi)을 받아, Catmull-Rom으로 그 사이를 채운 매끄러운 점/값 배열을
    /// 만든다. 양 끝 구간은 바깥쪽 접선 점이 없으므로 자기 자신을 복제해서
    /// 끝점에서 튀지 않게 한다(clamped Catmull-Rom).</summary>
    private static void BuildSmoothEdge(Vector2[] controlPoints, float[] controlHi, out Vector2[] outPoints, out float[] outHi)
    {
        int n = controlPoints.Length;
        int total = (n - 1) * FlameCurveSegments + 1;
        outPoints = new Vector2[total];
        outHi = new float[total];

        int idx = 0;
        for (int i = 0; i < n - 1; i++)
        {
            Vector2 p0 = controlPoints[System.Math.Max(i - 1, 0)];
            Vector2 p1 = controlPoints[i];
            Vector2 p2 = controlPoints[i + 1];
            Vector2 p3 = controlPoints[System.Math.Min(i + 2, n - 1)];

            int steps = (i == n - 2) ? FlameCurveSegments + 1 : FlameCurveSegments; // 마지막 구간만 끝점까지 포함.
            for (int s = 0; s < steps; s++)
            {
                float t = (float)s / FlameCurveSegments;
                outPoints[idx] = CatmullRom(p0, p1, p2, p3, t);
                outHi[idx] = Mathf.Lerp(controlHi[i], controlHi[i + 1], t);
                idx++;
            }
        }
    }

    /// <summary>불꽃 한 겹 — FlameProfile 제어점으로 기저는 넓고 끝은 뾰족한
    /// 실루엣의 오른쪽/왼쪽 변을 각각 계산한 뒤, 몸통 중간이 가장 많이 흔들리도록
    /// (bump = 0(기저)→1(중간)→0(끝)) Flicker(다중 사인파)를 더한다. 좌/우 변은
    /// 서로 다른 위상(phaseSeed와 +2.4rad 오프셋)을 써서 대칭이 아니라 자연스럽게
    /// 어긋나며 흔들린다. 각진 6개 제어점을 그대로 폴리곤 정점으로 쓰지 않고
    /// BuildSmoothEdge로 매끄러운 곡선으로 채운 뒤 그린다 — 직선 다각형 특유의
    /// 각진 느낌을 없앤다. 색은 DrawPolygon의 정점별 컬러 배열로 colorBase(기저)
    /// 에서 colorTip(끝)까지 그라디언트를 준다.</summary>
    private void DrawFlameLick(Vector2 basePos, float height, float width, double now, double phaseSeed,
        float alphaIntensity, Color colorBase, Color colorTip)
    {
        int n = FlameProfile.Length;
        var right = new Vector2[n];
        var left = new Vector2[n];
        var hiValues = new float[n];

        for (int i = 0; i < n; i++)
        {
            var (hi, widthRatio) = FlameProfile[i];
            hiValues[i] = hi;
            float halfWidth = width * 0.5f * widthRatio;
            float y = -hi * height;
            float bump = 4f * hi * (1f - hi); // 0(기저/끝) → 1(중간).
            float swayR = Flicker(now * BoostFlameWaveSpeed + hi * BoostFlameWaveFreq + phaseSeed) * BoostFlameWaveAmplitude * bump;
            float swayL = Flicker(now * BoostFlameWaveSpeed + hi * BoostFlameWaveFreq + phaseSeed + 2.4) * BoostFlameWaveAmplitude * bump;

            right[i] = basePos + new Vector2(halfWidth + swayR, y);
            left[i] = basePos + new Vector2(-halfWidth + swayL, y);
        }

        BuildSmoothEdge(right, hiValues, out var smoothRight, out var smoothRightHi);
        BuildSmoothEdge(left, hiValues, out var smoothLeft, out var smoothLeftHi);

        Color ColorAt(float hi) =>
            colorBase.Lerp(colorTip, hi) with { A = colorBase.A * (1f - hi * 0.25f) * alphaIntensity };

        var points = new Vector2[smoothRight.Length + smoothLeft.Length - 1];
        var colors = new Color[points.Length];
        int idx = 0;
        for (int i = 0; i < smoothRight.Length; i++) // 기저 → 끝(오른쪽 변).
        {
            points[idx] = smoothRight[i];
            colors[idx] = ColorAt(smoothRightHi[i]);
            idx++;
        }
        for (int i = smoothLeft.Length - 2; i >= 0; i--) // 끝 바로 아래 → 기저(왼쪽 변, 끝점은 이미 넣었으니 제외).
        {
            points[idx] = smoothLeft[i];
            colors[idx] = ColorAt(smoothLeftHi[i]);
            idx++;
        }

        DrawPolygon(points, colors);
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
