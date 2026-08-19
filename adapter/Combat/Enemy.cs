using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Core.Combat;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 오픈 아레나에 스폰되는 적. 피격 반응(스쿼시 애니메이션, 데미지 숫자, damageable
/// 그룹 등록)은 SandbagDummy와 동일한 방식을 그대로 따른다 — 차이는 체력이 있어서
/// 다 닳으면 죽고, 가만히 서 있는 대신 플레이어를 향해 걸어간다는 점.
///
/// 예전엔 ArenaPathGrid(Core.Pathfinding.GridAStar)로 일정 주기마다 플레이어까지의
/// 경로를 다시 찾아 웨이포인트를 따라갔지만(2026-08-12), 지형 고저차 때문에 A*가
/// 경사를 우회하려다 오히려 부자연스럽게 도는 문제가 있어 제거했다(2026-08-13). 이후
/// 한동안은 지형과 물리적으로 아예 충돌하지 않고 TerrainHeightField.SampleHeight로 매
/// 프레임 직접 높이를 스냅하는 방식을 썼는데, "메쉬를 무시하고 움직인다"는 피드백을
/// 계속 받았다.
///
/// **물리 기반 + 이중 안전망(2026-08-13 최종)** — CollisionMask에 지형 레이어를 다시
/// 포함시키고 FloorMaxAngle을 관대하게(기본 85도) 잡아서 실제 지형 메쉬 위를 걷고
/// MoveAndSlide가 경사를 타고 오르내리게 한다. 다만 첫 시도(순수 물리만)를 헤드리스로
/// 몇 초 이상 실제 돌려보니, Jolt가 가파른 콘케이브 트라이메시에서 드물게 바닥 접촉을
/// 완전히 잃고 다시는 안 붙는 채로 끝없이 자유낙하하는 버그가 나왔다(정확한 메커니즘은
/// 시각 디버깅 없이 확정 못했지만, 가파른/얇은 삼각형을 스치는 터널링 계열로 추정) —
/// 그래서 순수 물리 하나만 믿지 않고 안전망을 두 겹 더 둔다:
/// 1) TerminalFallSpeed — Velocity.Y가 이 이하로는 못 내려가게 매 프레임 잘라낸다.
///    is_on_floor()가 false로 잘못 보고되는 동안(실제로는 자리에 붙들려 있는데도)
///    중력이 계속 누적되는 경우가 있어서, 상한이 없으면 방치된 몬스터의 속도가
///    무한정 커져 언젠가 한 프레임 이동 거리(속도×delta)가 지형을 스치듯 뚫고
///    지나갈 만큼 커질 위험이 있다 — 그걸 원천 차단.
/// 2) RecoverIfFallenThroughTerrain — 실제 위치가 그 지점의 진짜 지면 높이
///    (TerrainHeightField.SampleHeight, 지형 메쉬 생성에 쓴 것과 같은 함수라 항상
///    일치)보다 FallRecoveryThreshold 이상 아래로 벌어지면 — 정상적인 물리 상태에서는
///    절대 이렇게까지 벌어질 일이 없으므로(경사를 타고 내려가는 정상 이동도 이
///    함수값을 거의 그대로 따라감) — 즉시 그 지면 높이로 되돌리고 수직 속도를 0으로
///    죽인다.
/// 둘 다 평소엔 전혀 개입하지 않고, 물리가 실패했을 때만 조용히 붙잡아준다. 헤드리스로
/// 15000프레임(약 4분) 실측한 결과, onFloor()가 잘못 false로 보고되는 사례 자체는
/// 여전히 종종 나오지만(전체 샘플의 1~2%) 실제 Y 위치가 지면보다 최대 3.7m 이상
/// 벌어진 적은 없었다(안전망 없이는 -20000m 이상까지 떨어졌었음) — 재시도 시 반드시
/// 헤드리스로 몇 초 이상 onFloor()/속도/위치를 찍어 검증할 것.
///
/// CharacterBody3D인 이유: Projectile/TickDamageEffect의 피격 판정(Area3D가
/// PhysicsBody3D를 감지)에 걸리려면 StaticBody가 아니라 실제로 움직이는 바디여야 하고,
/// 장애물과도 자연스럽게 충돌해야 하기 때문.
/// </summary>
public partial class Enemy : CharacterBody3D, IDamageable, IContactDamageSource
{
    private static readonly Texture2D GoblinTexture = GD.Load<Texture2D>("res://resources/sprite/enemy/goblin_sprite.png");
    /// <summary>"재앙의 군단" 전용 흑백 스프라이트(2026-08-18 사용자 요청: "스프라이트는
    /// 기존 몬스터의 흑백으로만 된 버전이야. (너가 직접 바꿔줘)") — 새 에셋 없이
    /// GoblinTexture를 런타임에 한 번 흑백으로 변환해서 재사용한다(정적 필드라 텍스처당
    /// 딱 한 번만 계산됨).</summary>
    private static readonly Texture2D LegionGoblinTexture = BuildGrayscaleTexture(GoblinTexture);

    /// <summary>Texture2D의 픽셀을 휘도(표준 Rec.601 가중치) 기준으로 흑백 변환한
    /// 새 텍스처를 만든다 — 알파는 그대로 유지해서 실루엣 모양은 안 바뀐다.</summary>
    private static Texture2D BuildGrayscaleTexture(Texture2D source)
    {
        Image image = source.GetImage();
        image.Convert(Image.Format.Rgba8);

        for (int y = 0; y < image.GetHeight(); y++)
        {
            for (int x = 0; x < image.GetWidth(); x++)
            {
                Color c = image.GetPixel(x, y);
                float luma = c.R * 0.299f + c.G * 0.587f + c.B * 0.114f;
                image.SetPixel(x, y, new Color(luma, luma, luma, c.A));
            }
        }

        return ImageTexture.CreateFromImage(image);
    }

    [Export] public NodePath IconPath = "Icon";
    /// <summary>아이콘이 카메라를 향해 회전하는 최대 속도(도/초) — 2026-08-18 사용자
    /// 요청: "빌보드 형식의 오브젝트들 y축 피벗 전환에 제한 수치 두기(더 자연스럽게
    /// 되기 용도)" — 유닛(Enemy) 얘기였다고 재확인. 네이티브 Enabled 빌보드(카메라가
    /// 움직이면 셰이더가 매 프레임 즉시 정확한 각도로 맞춤) 대신 Billboard를
    /// Disabled로 두고 SetupIcon 이후 매 물리 프레임 SpriteBillboard.
    /// RotateTowardCamera로 이 속도 상한을 걸며 직접 갱신한다 — 카메라가 몬스터
    /// 옆을 스치듯 지나가도 살짝 뒤처지며 부드럽게 따라온다. Y축(좌우)만이 아니라
    /// 상하 기울임까지 같이 제한한다 — Y축만 돌리고 상하를 아예 안 건드리면 카메라
    /// 높이가 다를 때 스프라이트가 찌그러져 "누워있는 것처럼" 보이는 문제가
    /// 있었다(재수정 이력, SpriteBillboard.RotateTowardCamera 참고).</summary>
    [Export] public float IconBillboardMaxDegreesPerSecond = 240f;
    [Export] public float SquashDuration = 0.06f;
    [Export] public float RecoverDuration = 0.24f;

    /// <summary>사망 연출(2026-08-18 사용자 요청: "몬스터 사망시 빨개지면서 뒤로
    /// 넘어가는 듯한 모션 후에 사라지게 해줘.(빠르게)") — 빌보드 스프라이트는
    /// 카메라를 향하도록 방향이 매 프레임 강제로 재계산되지만, 화면과 수직인 축
    /// (로컬 Z, 롤)으로의 회전은 billboard 셰이더가 건드리지 않고 그대로 반영된다
    /// — 이 특성을 이용해 몸체 전체를 로컬 Z축으로 넘어뜨린다. 어느 각도에서
    /// 봤든 항상 정확히 "카메라 반대쪽(뒤)"으로 쓰러지는 진짜 3D 낙하는 아니지만
    /// (빌보드라 원천적으로 불가능), 빨간 틴트 + 빠른 회전 + 가라앉음을 함께 주면
    /// "쓰러져 죽는다"는 인상은 충분히 준다.</summary>
    // 2026-08-18 재수정: "죽는 모션 너무 안보이니 좀만 느리게 해줘"(Tint 0.12→0.16,
    // Fall 0.22→0.38) → "사망 모션 진짜 조금만 더 길게"(Tint 0.16→0.2, Fall 0.38→0.5).
    [Export] public Color DeathTintColor = new(0.85f, 0.15f, 0.15f, 1f);
    [Export] public float DeathTintDuration = 0.2f;
    [Export] public float DeathFallDegrees = 85f;
    [Export] public float DeathFallDuration = 0.5f;
    [Export] public float DeathSinkDistance = 0.3f;

    /// <summary>"재앙의 군단" 전용 검은색 오오라(2026-08-18 사용자 요청: "재앙의
    /// 군단은 검은색 오오라가 발산되게 해줘") — DarkVariant일 때만 보이고, 나머지
    /// 몬스터는 이 노드가 항상 숨겨진 채로 남아 있다. 별도 파티클/텍스처 없이
    /// enemy.tscn의 반투명 검은 구체 하나를 스케일/알파로 숨쉬듯 부풀렸다 줄이는
    /// 방식(BlackAltar.OnBossAltarReady의 사인파 펄스와 같은 기법)으로 "발산되는"
    /// 느낌을 낸다.
    ///
    /// 성능 수정(2026-08-18, "재앙의 군단 소환되고 시간 지나면 렉 심해짐" 근본 원인
    /// 중 하나): enemy.tscn의 오라 SphereMesh가 cull_mode=Disabled(양면 렌더링)라
    /// 반투명 구체 하나당 프래그먼트 셰이딩이 2배였다 — 재앙의 군단 여러 마리가
    /// 겹치면 그만큼 오버드로우가 누적됨. 기본값(Back, 단면)으로 되돌리고 구체
    /// 세그먼트(radial_segments/rings)도 32/16 → 16/8로 낮췄다 — 흐릿한 반투명
    /// 오라라 이 정도 디테일 차이는 시각적으로 거의 안 보인다.</summary>
    [Export] public NodePath AuraPath = "Aura";
    [Export] public float AuraPulseHz = 0.6f;
    [Export] public float AuraBaseScale = 1.0f;
    [Export] public float AuraScaleAmplitude = 0.18f;
    [Export] public float AuraBaseAlpha = 0.35f;
    [Export] public float AuraAlphaAmplitude = 0.2f;

    private MeshInstance3D? _aura;

    /// <summary>목표(플레이어)와 이 거리보다 가까워지면 멈춘다 — 0으로 두면 정확히 그
    /// 지점을 못 맞혀서 제자리에서 미세하게 떨림이 생길 수 있어 어느 정도 여유를 둔다.</summary>
    [Export] public float StopDistance = 0.6f;

    /// <summary>"충격탄" 충격파에 끌려올 때(Pull) 목표(충격파 중심 — 보통 플레이어
    /// 위치)와 이 거리보다 가까워지면 멈춘다 — StopDistance(0.6)를 그대로 쓰면
    /// 플레이어 콜리전 반폭(0.4) + 몬스터 콜리전 반폭(0.4) = 0.8보다 작아서 몬스터가
    /// 플레이어 몸통 안으로 파고들었고, 그러면서 물리 겹침을 풀려는 Jolt가 몬스터를
    /// 위로(플레이어 머리 위로) 밀어내는 원인 중 하나였다(2026-08-14 사용자 요청:
    /// "플레이어 머리 위에 올라오면 안됨"). 둘의 콜리전 반폭 합보다 넉넉하게 잡는다.</summary>
    [Export] public float PullStopDistance = 0.9f;

    [Export] public float Gravity = 20f;

    /// <summary>몬스터가 물리적으로 "바닥"(오를 수 있음)으로 취급하는 최대 경사(도).
    /// 플레이어(FpsController.FloorMaxAngleDegrees ≈ 36.87도)보다 훨씬 관대하게 잡아서
    /// 이 게임의 절벽 대부분을 걷어 올린다. 격리된 콘솔 프로젝트로 실측한 결과(2026-08-13,
    /// TerrainHeightField.QuadTriangleSlopes 기준 실제 삼각형 경사, 15개 시드) 기본 설정
    /// (HeightStep=3)에서 최악의 경우 약 69.9도까지 나왔다 — 단순히 "청크 경계 하나당
    /// 높이차/TerrainStep"으로 추정하면 약 56도지만, 지형 메쉬가 항상 대각선(p00-p11)
    /// 으로 갈라지는 체커보드 패턴 때문에 실제로는 그보다 훨씬 가팔라질 수 있다는 게
    /// 이미 문서화된 교훈이라(TerrainHeightField 클래스 주석), 여유를 넉넉히 둬야 한다.
    /// HeightStep=4에서 75.0도, 5에서 78.2도까지 올라갔으므로, HeightStep이나
    /// MaxAdjacentTierJump를 키우면 이 값도 같이 올릴 것 — 안 그러면 몬스터가 절벽
    /// 아래에서 못 올라오고 막힌다.</summary>
    [Export] public float FloorMaxAngleDegrees = 85f;

    /// <summary>지면 위로 띄우는 높이 — 콜리전 셰이프 절반 높이와 맞춰서 바닥이
    /// 지면에 닿게 한다(2026-08-14 재수정: 캡슐 콜라이더 → 박스 콜라이더로 교체하며
    /// 0.9 → 0.5로 조정, enemy.tscn의 BoxShape3D size.y=1.0의 절반 — 캡슐은 몹끼리
    /// 타고 오를 때 둥근 곡면 때문에 매 프레임 레이캐스트가 잡는 표면 높이가 미세하게
    /// 흔들려서 "통통 튀며 올라감" 문제가 있었고, 콜리전 자체도 goblin_sprite.png
    /// 실제 렌더 크기(26px×0.04=1.04m)보다 훨씬 컸다(기존 캡슐 height=1.8) — 사용자
    /// 요청: "사각형 큐브 콜라이더로 바꾸고... 스프라이트 크기랑 콜리전 크기랑
    /// 안맞는거 같아(콜리전이 더 큼) 조절해줘"). EnemySpawner.SpawnGroundOffset과
    /// 같은 값으로 유지할 것. 낙하 안전망(FallRecoveryThreshold)이 복구할 때 이
    /// 오프셋만큼 지면 위로 되돌린다.</summary>
    [Export] public float GroundOffset = 0.5f;

    /// <summary>Velocity.Y가 이보다 더 떨어지지 않게 매 프레임 잘라낸다 — 헤드리스
    /// 실측(2026-08-13)으로 발견한 부작용 방지용: is_on_floor()가 false로 잘못 보고되는
    /// 동안에도(실제로는 위치가 지면에 붙들려 있는데) 매 프레임 중력이 계속 누적되는
    /// 경우가 있어서, 아무 상한 없이 두면 오래 방치된 몬스터의 속도가 수백~수천 m/s까지
    /// 무한정 커질 수 있다 — 위치 자체는 FallRecoveryThreshold가 매 프레임 계속
    /// 바로잡아 안 보이지만, 그 속도가 언젠가 한 프레임 만에 지형을 스치듯 뚫고 지나갈
    /// 만큼(거리 = 속도 × delta) 커지는 걸 막기 위한 이중 안전장치.</summary>
    [Export] public float TerminalFallSpeed = 40f;

    /// <summary>실제 위치가 그 지점의 진짜 지면 높이보다 이만큼(m) 아래로 벌어지면 물리가
    /// 실패했다고 보고 즉시 지면으로 복구한다 — 절벽 하나 높이(기본 HeightStep=3m) 근처로
    /// 잡아서, 정상적인 경사 이동(항상 실제 지면과 거의 붙어 있음)은 절대 건드리지 않고
    /// Jolt가 바닥 접촉을 완전히 잃고 자유낙하하는 버그만 빠르게(0.5~0.6초 안) 잡는다.</summary>
    [Export] public float FallRecoveryThreshold = 2.5f;

    /// <summary>다른 몬스터를 벽처럼 타고 오르는 기능(2026-08-14 사용자 요청:
    /// "몬스터들은 다른 몬스터들도 벽 취급해서 타고 올라갈 수 있게 해줘") — 여러
    /// 번 재수정을 거쳤다:
    /// 1차) MoveAndSlide 충돌 노멀 판정 → "작동 안 함"(둥근 캡슐끼리 스치듯
    ///    미끄러져 지나가 접촉 자체가 잘 안 잡힘).
    /// 2차) 근처에 있으면 무조건 Velocity.Y에 최소 속도를 매 프레임 얹음 →
    ///    "무한으로 솟구침"(높이와 무관하게 근처에 있는 한 매 프레임 재부팅됨).
    /// 3차) 이웃보다 상대적으로 높아지면 그침 → 두 몬스터가 서로를 동시에 보고
    ///    동시에 밀어올리면 나란히 발맞춰 올라가 높이 차가 안 벌어짐.
    /// 4차) 지형 절대 높이로 상한을 검 → 무한 상승은 막았지만 "둘이 같이 상한까지
    ///    솟구쳐서 별로"(사용자 재수정: "높이 비교하는 방식으로 하지 말고 그냥
    ///    타고 올라가게 하셈").
    /// 최종) Velocity에 속도를 얹는 방식을 완전히 버리고, 이동 방향 앞쪽을
    ///    레이캐스트로 직접 찔러 다른 몬스터의 "진짜 콜리전 표면 높이"를 재서
    ///    그 실제 높이까지만(MoveToward로 부드럽게) 위치를 직접 끌어올린다 —
    ///    상수로 정한 가상의 상한이 아니라 실제 지오메트리에 의해서만 결정되므로
    ///    구조적으로 그 이상 못 올라간다("높이 비교" 자체가 필요 없어짐).
    /// ClimbOverBlockingMonsters 참고.</summary>
    [Export] public float ClimbProbeDistance = 0.5f;
    /// <summary>레이캐스트를 아래로 쏘기 시작하는, 지금 위치 기준 높이(m) — 이보다
    /// 높은 장애물은 애초에 감지되지 않으므로 사실상 "한 번에 탈 수 있는 최대
    /// 높이" 역할도 겸한다(몬스터 콜리전 높이 1.0보다 넉넉하게, 2026-08-14
    /// 캡슐→박스 교체로 2.2 → 1.3 하향).</summary>
    [Export] public float ClimbMaxStepHeight = 1.3f;
    [Export] public float ClimbRiseSpeed = 6f;

    /// <summary>"충격탄" 스킬의 충격파(ShockwaveEffect, 2026-08-14 사용자 요청: "충격파
    /// 크기만큼의 범위의 몹을 중앙으로 모으는 효과를 넣어줘")가 발동하면 SkillCaster가
    /// 이 시간(초) 동안 velocity.X/Z를 매 프레임 Pull이 지정한 지점 쪽으로 강제한다 —
    /// 그동안은 _target(플레이어) 추격 로직을 건너뛴다. 시간이 다 되면 자동으로
    /// 원래 추격으로 복귀한다(별도 해제 호출 불필요).</summary>
    [Export] public float PullDuration = 0.5f;

    /// <summary>Pull이 걸리는 순간부터 이 시간(초) 동안 TakeDamage를 전부 무시한다
    /// (2026-08-18 사용자 요청: "충격탄 스킬에 무적시간 1초정도 넣어줘. 몹
    /// 끌어당겨질때 다 맞아버려") — 끌려오는 동안 여러 몬스터가 한 지점(플레이어
    /// 앞)에 뭉치는데, 그 상태로 계속 쏘면 산탄 펠릿 하나하나가 각자 명중 판정을
    /// 받아 순식간에 과다 피해를 입는다. PullDuration(0.5초)보다 살짝 길게 잡아서
    /// 끌려오는 내내 + 도착 직후 잠깐까지 보호한다. 최초 충격파 데미지(SkillCaster.
    /// ApplyShockwavePull)는 Pull 호출보다 먼저 적용되므로 이 무적과 무관하게
    /// 정상적으로 들어간다.</summary>
    [Export] public float PullInvincibilitySeconds = 1f;

    private float _pullTimer;
    private Vector3 _pullTarget;
    private float _pullSpeed;
    private float _pullInvincibleTimer;

    private Sprite3D? _icon;

    private HitSquashEffect _hitSquash = null!;
    private EnemyDefinition _definition = new("enemy", "Enemy", 30.0, 2.0, 5.0, false);
    private double _health;
    private bool _dead;

    private TerrainHeightField? _heightField;
    private Node3D? _target;

    private int _climbProbeCounter;
    private float _climbProbeAccumulatedDelta;

    /// <summary>PlayerHurtZone이 IContactDamageSource로 읽는 값 — 몬스터 종류마다
    /// 다르다(2026-08-18, "재앙의 군단"은 4배).</summary>
    public double ContactDamage => _definition.ContactDamage;

    public void Configure(EnemyDefinition definition, TerrainHeightField heightField, Node3D target)
    {
        _definition = definition;
        _health = definition.MaxHealth;
        _heightField = heightField;
        _target = target;
    }

    public override void _Ready()
    {
        AddToGroup("damageable");
        // "충격탄" 스킬(shotgun_impact, 2026-08-14)이 비행 중 몬스터 충돌만 선택적으로
        // 무시하기 위한 그룹 — FpsController.SetMonsterCollisionIgnored 참고. 레이어/
        // 마스크 대신 CharacterBody3D 충돌 예외 목록을 쓰므로 Projectile/ShotgunMine의
        // Area3D 피격 판정(damageable 그룹, 레이어 기반)에는 전혀 영향을 주지 않는다.
        AddToGroup("monster");
        SetupIcon();
        SetupAura();
        _hitSquash = new HitSquashEffect(this, SquashDuration, RecoverDuration);
        FloorMaxAngle = Mathf.DegToRad(FloorMaxAngleDegrees);
        // 레이어 1(장애물/경계벽) + 레이어 2(지형) — 실제 지형 메쉬와 물리적으로 충돌하며
        // FloorMaxAngle 안에서는 경사를 타고 오른다(player.tscn과 같은 마스크).
        CollisionMask = 3;
    }

    /// <summary>DarkVariant가 아닌 몬스터는 SetupAura가 _aura를 null로 남겨두므로
    /// 매 프레임 즉시 반환 — 오오라 연산 비용이 전혀 들지 않는다.</summary>
    public override void _Process(double delta)
    {
        if (_aura is null)
            return;

        double now = Time.GetTicksMsec() / 1000.0;
        float pulse = (float)(Mathf.Sin(now * Mathf.Tau * AuraPulseHz) * 0.5 + 0.5);

        _aura.Scale = Vector3.One * (AuraBaseScale + pulse * AuraScaleAmplitude);

        if (_aura.MaterialOverride is StandardMaterial3D material)
        {
            Color c = material.AlbedoColor;
            // 커질 때(pulse↑) 옅어지고, 작아질 때 진해져서 "뭉쳤다 퍼진다"는 느낌을 낸다.
            material.AlbedoColor = c with { A = AuraBaseAlpha + (1f - pulse) * AuraAlphaAmplitude };
        }
    }

    private void SetupIcon()
    {
        if (!HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
            return;
        // Billboard는 Disabled로 두고 _PhysicsProcess에서 직접 회전 속도를 제한하며
        // 갱신한다(IconBillboardMaxDegreesPerSecond 참고).
        SpriteBillboard.ApplyTo(icon, _definition.DarkVariant ? LegionGoblinTexture : GoblinTexture,
            billboard: BaseMaterial3D.BillboardModeEnum.Disabled);
        _icon = icon;
    }

    private void SetupAura()
    {
        if (!_definition.DarkVariant || !HasNode(AuraPath) || GetNode(AuraPath) is not MeshInstance3D aura)
            return;
        _aura = aura;
        _aura.Visible = true;
    }

    /// <summary>"충격탄" 충격파 반경 안의 몬스터를 towardPosition(충격파 중심 —
    /// 보통 플레이어 위치) 쪽으로 PullDuration 동안 끌어당긴다(2026-08-14 사용자
    /// 요청). SkillCaster가 충격파 스폰과 동시에 반경 안 "monster" 그룹 전부에
    /// 호출한다.</summary>
    public void Pull(Vector3 towardPosition, float speed)
    {
        if (_dead)
            return;
        _pullTimer = PullDuration;
        _pullTarget = towardPosition;
        _pullSpeed = speed;
        _pullInvincibleTimer = PullInvincibilitySeconds;
    }

    public override void _PhysicsProcess(double delta)
    {
        // 사망(_dead) 이후에도 계속 갱신 — 예전 네이티브 빌보드 셰이더는 스크립트
        // 진행 여부와 무관하게 매 프레임 카메라를 따라 재계산됐으므로(사망 연출
        // 중에도 계속 정면을 향함), 그 느낌을 그대로 유지하려면 아래 이동/AI 로직의
        // _dead 조기 반환보다 먼저 실행해야 한다.
        if (_icon is not null && GetViewport().GetCamera3D() is { } camera)
            SpriteBillboard.RotateTowardCamera(_icon, camera, IconBillboardMaxDegreesPerSecond, (float)delta);

        if (_dead || _target is null)
            return;

        if (_pullInvincibleTimer > 0f)
            _pullInvincibleTimer -= (float)delta;

        Vector3 velocity = Velocity;
        velocity.Y = Mathf.Max(velocity.Y - Gravity * (float)delta, -TerminalFallSpeed);

        // 오르기 판정용으로 "원래 가려던 방향"을 따로 기억해둔다 — MoveAndSlide 이후의
        // Velocity를 쓰면 안 된다(2026-08-14 사용자 재수정: "이렇게 하니까 아예 몬스터
        // 위로 올라가지 못함" 버그 원인). 캡슐과 달리 박스는 서로 평평한 면끼리 정면으로
        // 맞부딪히면 미끄러질 각도가 거의 없어서, MoveAndSlide가 그 방향의 속도를 거의
        // 0으로 흡수해버리는 경우가 흔하다 — 그러면 그 직후 Velocity를 보고 "지금 안
        // 움직이는 중이니 오를 필요 없음"으로 잘못 판단해 정작 막혀서 멈춘 그 순간에
        // 오르기 판정 자체가 실행되지 않았다.
        Vector3 intendedDir = Vector3.Zero;

        if (_pullTimer > 0f)
        {
            _pullTimer -= (float)delta;
            Vector3 toPull = _pullTarget - GlobalPosition;
            toPull.Y = 0f;

            if (toPull.Length() > PullStopDistance)
            {
                intendedDir = toPull.Normalized();
                velocity.X = intendedDir.X * _pullSpeed;
                velocity.Z = intendedDir.Z * _pullSpeed;
            }
            else
            {
                velocity.X = 0f;
                velocity.Z = 0f;
            }
        }
        else
        {
            Vector3 toTarget = _target.GlobalPosition - GlobalPosition;
            toTarget.Y = 0f;

            if (toTarget.Length() > StopDistance)
            {
                intendedDir = toTarget.Normalized();
                velocity.X = intendedDir.X * (float)_definition.MoveSpeed;
                velocity.Z = intendedDir.Z * (float)_definition.MoveSpeed;
            }
            else
            {
                velocity.X = 0f;
                velocity.Z = 0f;
            }
        }

        Velocity = velocity;
        MoveAndSlide();

        // 오르기 판정 레이캐스트(ClimbProbeDistanceFractions당 1발, 최대 3발)를 매
        // 물리 프레임 대신 ClimbProbeIntervalFrames 프레임마다 한 번만 쏜다 — 몬스터
        // 수에 비례해 스케일하는 부분이라(추격 중엔 intendedDir이 거의 항상 0이
        // 아니라서 매 프레임 실행됨) 순수 최적화로 완화한다(2026-08-18 리팩토링).
        // 건너뛴 프레임들의 delta를 누적해서 넘기므로 ClimbRiseSpeed 기준 실제
        // 상승 속도(m/s)는 그대로 유지되고, 다만 상승이 프레임당이 아니라
        // ClimbProbeIntervalFrames마다 한 번씩 계단식으로 갱신된다 — 60fps 기준
        // 2프레임(약 33ms) 간격이라 체감상 오르기 동작이 달라지지 않는다.
        _climbProbeAccumulatedDelta += (float)delta;
        _climbProbeCounter++;
        if (_climbProbeCounter >= ClimbProbeIntervalFrames)
        {
            _climbProbeCounter = 0;
            ClimbOverBlockingMonsters(intendedDir, _climbProbeAccumulatedDelta);
            _climbProbeAccumulatedDelta = 0f;
        }
        RecoverIfFallenThroughTerrain();
    }

    /// <summary>이동 방향 앞쪽(ClimbProbeDistance)에서 ClimbMaxStepHeight 높이부터
    /// 바로 아래로 레이캐스트를 쏴서 다른 "monster"의 실제 콜리전 표면을 직접
    /// 찾는다 — 맞으면 그 실제 표면 높이(+GroundOffset)까지만 ClimbRiseSpeed로
    /// 부드럽게(MoveToward) 위치를 끌어올린다. Velocity에 속도를 얹는 예전 방식들과
    /// 달리 "이 이상 못 올라간다"는 상한이 레이캐스트가 실제로 찾아낸 표면
    /// 그 자체이므로, 따로 높이를 비교하거나 상수로 상한을 정할 필요가 없다
    /// (2026-08-14 사용자 요청, 여러 재수정 끝에 최종 변경 — 클래스 doc 참고).
    ///
    /// "monster" 그룹만 대상이라 애초에 플레이어는 절대 안 걸린다("몬스터들이
    /// 플레이어는 벽처럼 넘으면 안됨") — 혹시 몰라 hitNode.IsInGroup("player")도
    /// 한 번 더 방어적으로 제외한다.
    ///
    /// intendedDir은 MoveAndSlide 이후의 Velocity가 아니라 그 전에 "원래 가려던
    /// 방향"을 그대로 넘겨받는다(2026-08-14 재수정: "아예 몬스터 위로 올라가지
    /// 못함" 버그 수정) — 박스 콜라이더끼리 평평한 면으로 정면 충돌하면 MoveAndSlide가
    /// 그 방향 속도를 거의 0으로 흡수해버려서, 정작 막혀서 멈춘 그 순간에 Velocity
    /// 기준으로는 "안 움직이는 중"으로 보여 오르기 판정 자체가 실행되지 않았었다.
    ///
    /// 레이 하나만 정확히 ClimbProbeDistance 지점을 찔렀더니 이웃 폭(약 0.8m)에
    /// 비해 살짝만 어긋나도 쉽게 빗나가서 "올라탔다가 못 올라탔다가 거림"이라는
    /// 피드백을 받았다(2026-08-14) — ClimbProbeDistanceFractions로 이동 방향을
    /// 따라 여러 지점을 순서대로 찔러봐서 명중률을 높인다.</summary>
    private static readonly float[] ClimbProbeDistanceFractions = { 0.3f, 0.6f, 1.0f };

    /// <summary>오르기 판정 레이캐스트를 매 물리 프레임이 아니라 이 프레임마다 한 번씩만
    /// 쏜다 — 60fps 기준 2프레임(약 33ms)이라 체감 차이 없이 레이캐스트 수를 절반으로
    /// 줄인다.</summary>
    private const int ClimbProbeIntervalFrames = 2;

    private void ClimbOverBlockingMonsters(Vector3 intendedDir, float delta)
    {
        if (intendedDir.LengthSquared() < 0.01f)
            return; // 원래 가려던 방향이 없으면(목표에 거의 도착) 오를 이유도 없다.

        Vector3 moveDir = intendedDir.Normalized();
        var spaceState = GetWorld3D().DirectSpaceState;
        var exclude = new Godot.Collections.Array<Rid> { GetRid() };

        foreach (float fraction in ClimbProbeDistanceFractions)
        {
            Vector3 probeOrigin = GlobalPosition + moveDir * (ClimbProbeDistance * fraction) + Vector3.Up * ClimbMaxStepHeight;
            Vector3 probeEnd = probeOrigin + Vector3.Down * (ClimbMaxStepHeight + 0.5f);

            var query = PhysicsRayQueryParameters3D.Create(probeOrigin, probeEnd);
            query.Exclude = exclude;
            var hit = spaceState.IntersectRay(query);
            if (hit.Count == 0)
                continue;
            if (hit["collider"].As<GodotObject>() is not Node hitNode || !hitNode.IsInGroup("monster") || hitNode.IsInGroup("player"))
                continue;

            float targetY = hit["position"].AsVector3().Y + GroundOffset;
            if (targetY <= GlobalPosition.Y + 0.02f)
                continue; // 이미 그 높이거나 더 위 — 이 지점은 오를 이유 없음(다른 지점은 계속 검사).

            Vector3 pos = GlobalPosition;
            pos.Y = Mathf.MoveToward(pos.Y, targetY, ClimbRiseSpeed * delta);
            GlobalPosition = pos;

            if (Velocity.Y < 0f)
            {
                Vector3 velocity = Velocity;
                velocity.Y = 0f; // 오르는 중엔 낙하 속도를 취소 — 다음 프레임부터 중력이 다시 자연스럽게 붙는다.
                Velocity = velocity;
            }
            return;
        }
    }

    /// <summary>Jolt가 드물게 바닥 접촉을 완전히 잃고 자유낙하하는 버그(2026-08-13 헤드리스
    /// 실측으로 확인)를 잡는 안전망. 정상적인 물리 상태에서는 발동하지 않는다.</summary>
    private void RecoverIfFallenThroughTerrain()
    {
        if (_heightField is null)
            return;

        Vector3 pos = GlobalPosition;
        float groundY = (float)_heightField.SampleHeight(pos.X, pos.Z) + GroundOffset;
        if (groundY - pos.Y <= FallRecoveryThreshold)
            return;

        pos.Y = groundY;
        GlobalPosition = pos;
        Vector3 velocity = Velocity;
        velocity.Y = 0f;
        Velocity = velocity;
    }

    public void TakeDamage(double amount, string elementId)
    {
        if (_dead || _pullInvincibleTimer > 0f)
            return;

        _health -= amount;
        DamageNumberSpawner.Spawn(this, GlobalPosition + Vector3.Up * 1.3f, amount, elementId);

        if (_health <= 0)
        {
            Die();
            return;
        }

        _hitSquash.Play();
    }

    private const string LegionId = "legion";

    private void Die()
    {
        if (_dead)
            return;
        _dead = true;
        GD.Print($"[Enemy] {_definition.DisplayName} 처치됨");

        var gameManager = GetNode<GameManager>("/root/GameManager");
        // 사망 화면 "처치한 유닛" 표시용 — 종류 무관, 상한 없이 전부 센다.
        gameManager.RegisterKill();

        // "일반 몬스터 처치" 목표는 이름 그대로 일반 몬스터 전용 — "재앙의 군단"은
        // 별도 타이머로 등장하는 이질적인 몬스터라(2026-08-18 사용자 요청) 이 카운터에
        // 안 들어간다.
        if (_definition.Id != LegionId)
            gameManager.RegisterNormalMonsterKill();

        PlayDeathAnimation();
    }

    /// <summary>빨갛게 물들면서 옆으로 픽 쓰러지고 가라앉는 짧은 연출 뒤에 먼지
    /// 이펙트를 띄우고 사라진다(2026-08-18 사용자 요청, 클래스 doc 참고).</summary>
    private void PlayDeathAnimation()
    {
        var tween = CreateTween();
        tween.SetParallel(true);

        if (HasNode(IconPath) && GetNode(IconPath) is Sprite3D icon)
        {
            tween.TweenProperty(icon, "modulate", DeathTintColor, DeathTintDuration)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        }

        tween.TweenProperty(this, "rotation:z", Mathf.DegToRad(DeathFallDegrees), DeathFallDuration)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
        tween.TweenProperty(this, "position:y", Position.Y - DeathSinkDistance, DeathFallDuration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);

        tween.Chain().TweenCallback(Callable.From(FinishDeath));
    }

    private void FinishDeath()
    {
        // 2026-08-18 사용자 요청: "몬스터 사망시의 이펙트도 하나 추가해주고".
        EnemyDeathEffectSpawner.Spawn(this, GlobalPosition);
        QueueFree();
    }
}
