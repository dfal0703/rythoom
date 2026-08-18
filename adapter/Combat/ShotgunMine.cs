using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 산탄 지뢰(콤보 "지뢰탄" — shotgun_mine, 2026-08-14) 펠릿 하나. 일반 Projectile과
/// 달리 뭔가에 부딪혀도 바로 사라지지 않는다:
/// 1) 날아가다 적을 직접 맞히면 그 자리에서 즉시 터진다.
/// 2) 지형/장애물처럼 데미지를 못 주는 걸 맞으면 그 자리에 "착지"해서 잠깐
///    (ArmDelaySeconds) 뒤 무장된 지뢰로 바뀐다. 무장된 뒤 적이 ExplosionRadius
///    안으로 들어오면 그 순간 터진다. 아무도 안 걸리면 LingerSeconds 뒤 그냥
///    사라진다(맵에 지뢰가 무한정 쌓이지 않도록).
///
/// 무장 후 폭발 판정은 Area3D 겹침(TickDamageEffect의 GetOverlappingBodies 방식)이
/// 아니라 "damageable" 그룹 전체와의 거리 계산으로 한다 — 콜리전 모양을 매 순간
/// 늘렸다 줄였다 하면 물리 갱신이 한 프레임 늦게 반영될 수 있어서, 판정 자체를
/// 순수 수학(거리 비교)으로 해서 그 문제를 원천적으로 피한다.
///
/// 터질 때 ExplosionEffectSpawner로 짧은 폭발 플래시를 남긴다(2026-08-14 사용자
/// 요청: "폭발하는 이펙트도 있었으면 좋겠어") — 실제 반경(ExplosionRadius)만큼
/// 크기를 맞춰서 데미지 범위와 시각 효과가 일치하게 한다.
///
/// 버그 수정(2026-08-14, 배틀맵에서 지뢰가 바닥에 착지하지 않고 사라짐): Area3D
/// 기본 collision_mask는 1이라 장애물/벽(레이어 1)만 감지하고 실제 지형 바닥
/// (ProceduralArena.TerrainCollisionLayer = 2)은 못 봤다 — 로비 바닥은 우연히
/// 레이어 1 기본값이라 안 드러났지만, 배틀맵 지형은 레이어 2라 지뢰가 땅을 그냥
/// 통과해버리고 MaxFlightSeconds 뒤 지면 아래 허공에서 "착지" 처리됐다. shotgun_mine.
/// tscn에서 collision_mask = 3(장애물+지형)으로 고쳐서 실제 지형 표면에 닿는 순간
/// Land()가 걸리게 했다.
///
/// 재수정(2026-08-14, "지뢰탄이 허공에서 최대거리에 도달해 점착되는 현상 고쳐주고,
/// 포물선으로 빠르게 떨어지도록 해줘"):
/// 1) 예전엔 방향×Speed로 직선 등속 비행만 하다가 MaxFlightSeconds가 지나면
///    "아무것도 못 맞혀도" Land()를 불러 그 순간 떠 있던 허공 자리를 그대로
///    "착지"로 취급했다 — 그래서 뭔가에 부딪히기 전에 시간이 다 되면 허공에 등등
///    떠서 붙어버리는 것처럼 보였다. 이제 시간 초과는 Land()가 아니라 QueueFree()로
///    바꿔서, 아무것도 못 맞혔으면 그냥 조용히 사라진다(Projectile.MaxLifetime과
///    같은 방식) — "착지"는 오직 실제로 뭔가에 부딪혔을 때만 일어난다.
/// 2) 직선 등속 비행에 중력(FallGravity)을 더해 진짜 포물선 궤적으로 날아가게 했다 —
///    비행 시작 시 Direction×Speed를 초기 속도로 삼고, 매 프레임 Velocity.Y에서
///    FallGravity×delta를 깎는다. FallGravity를 일반 캐릭터보다 확 크게(30) 잡아서
///    "빠르게 떨어지는" 박격포탄 같은 느낌을 낸다(사실적인 낙하가 아니라 의도적인
///    과장 — 사용자 지정: "포물선으로 빠르게 떨어지도록").
///
/// 버그 수정(2026-08-18, "지뢰탄이 한번씩 땅바닥으로 꺼져버리는 현상 발생. 주로
/// 위를 보고 발사할 때"): 비행 중 충돌 감지를 Area3D.BodyEntered(겹침 신호)에만
/// 맡겼던 게 원인 — 겹침 판정은 그 물리 프레임에 실제로 겹쳐 있어야만 발동하는
/// 이산적 검사라, 한 프레임 이동 거리가 지형(두께 없는 트라이메시)을 완전히
/// 통과해버리면 겹침 자체가 한 번도 안 잡히고 그대로 뚫고 지나간다. 위를 보고
/// 쏘면 거의 수직으로 솟았다 그대로 떨어지는 궤적이 되는데, 정점에서부터
/// FallGravity(30)로 오래 가속하며 떨어지다 보니 지면 높이에 도달할 즈음엔
/// 수직 속도가 상당히 커져(프레임당 이동 거리 수십 cm) 콜리전 반지름(0.06m)짜리
/// 지형 표면을 그대로 관통하기 쉬웠다. 매 프레임 "이번 프레임에 움직일 구간"을
/// 레이캐스트(PhysicsDirectSpaceState3D.IntersectRay)로 먼저 스캔해서, 그 구간
/// 안에서 뭔가에 부딪히면 통과 없이 정확히
/// 그 지점에서 멈추도록(TrySweepHit) 바꿨다 — Area3D 겹침 신호(OnBodyEntered)는
/// 더 이상 비행 중 충돌 감지에 쓰지 않는다.
/// </summary>
public partial class ShotgunMine : Area3D
{
    [Export] public float Speed = 26f;
    /// <summary>포물선 낙하 가속도 — 일반 캐릭터 중력(20)보다 크게 잡아서 지뢰가
    /// 빠르게 뚝 떨어지는 느낌을 낸다(2026-08-14 사용자 요청: "포물선으로 빠르게
    /// 떨어지도록 해줘").</summary>
    [Export] public float FallGravity = 30f;
    /// <summary>이 시간 안에 아무것도 못 맞히면 그냥 사라진다(QueueFree) — 예전엔
    /// 이 시점에 Land()를 불러 허공에 "착지"한 것처럼 붙어버리는 버그가 있었다.</summary>
    [Export] public float MaxFlightSeconds = 2.0f;
    [Export] public float ArmDelaySeconds = 0.35f;
    /// <summary>착지 후 아무도 안 걸렸을 때 스스로 사라지기까지의 시간 — 2026-08-14
    /// 재수정: 8초 → 24초(기존 대비 3배, 사용자 지정).</summary>
    [Export] public float LingerSeconds = 24f;
    /// <summary>2026-08-14 재수정: 3m → 1m → 1.5m(기존 대비 1.5배, 사용자 지정).</summary>
    [Export] public float ExplosionRadius = 1.5f;
    [Export] public NodePath IconPath = "Icon";

    private static readonly Color MineColor = new(0.85f, 0.1f, 0.1f);

    public Vector3 Direction { get; private set; } = Vector3.Forward;
    public double Damage { get; private set; }
    public string WeaponId { get; private set; } = "";

    /// <summary>무장 후 폭발 판정(damageable 그룹 전체 스캔)을 몇 물리 프레임마다
    /// 한 번씩만 하도록 완화 — 지뢰탄이 20~30발까지 나가고 최대 24초(LingerSeconds)
    /// 무장 상태를 유지하다 보니 지뢰 수 × 몬스터 수 × 60fps로 스케일하던 걸,
    /// 4프레임(60fps 기준 약 67ms)에 한 번으로 줄여도 "밟으면 터짐" 체감에는 차이가
    /// 없다(2026-08-18 리팩토링, 순수 최적화 — 폭발 판정 로직 자체는 그대로).</summary>
    private const int DetonateScanIntervalFrames = 4;

    private Vector3 _velocity;
    private float _flightElapsed;
    private bool _landed;
    private float _landedElapsed;
    private bool _armed;
    private int _detonateScanCounter;

    public void Configure(Vector3 direction, double damage, string weaponId)
    {
        Direction = direction.Normalized();
        Damage = damage;
        WeaponId = weaponId;
    }

    public override void _Ready()
    {
        _velocity = Direction * Speed;

        if (HasNode(IconPath) && GetNode(IconPath) is Sprite3D icon)
            SpriteBillboard.ApplyTo(icon, PlaceholderSprite.OrbTexture, MineColor);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!_landed)
        {
            _velocity.Y -= FallGravity * (float)delta;
            Vector3 from = GlobalPosition;
            Vector3 to = from + _velocity * (float)delta;

            if (TrySweepHit(from, to, out Vector3 hitPosition, out Node3D? hitBody))
            {
                GlobalPosition = hitPosition;
                if (hitBody is IDamageable)
                    TryDetonate(); // 날아가다 적을 직접 맞히면 그 자리에서 즉시 폭발.
                else
                    Land(); // 지형/벽/장애물 등과 부딪히면 그 자리에 착지해서 지뢰로 전환.
                return;
            }

            GlobalPosition = to;

            _flightElapsed += (float)delta;
            if (_flightElapsed >= MaxFlightSeconds)
                QueueFree(); // 뭔가에 부딪히기 전에 시간 초과 — 허공에 "착지"하지 않고 그냥 사라진다.
            return;
        }

        _landedElapsed += (float)delta;
        if (!_armed && _landedElapsed >= ArmDelaySeconds)
            _armed = true;

        if (_armed)
        {
            _detonateScanCounter++;
            if (_detonateScanCounter >= DetonateScanIntervalFrames)
            {
                _detonateScanCounter = 0;
                if (TryDetonate())
                    return;
            }
        }

        if (_landedElapsed >= LingerSeconds)
            QueueFree();
    }

    /// <summary>이번 물리 프레임에 실제로 이동할 구간(from→to)을 레이캐스트로 미리
    /// 스캔해서, 그 구간 안에서 뭔가에 부딪히면 통과하지 못하도록 정확히 그
    /// 지점에서 멈춘다 — Area3D 겹침 신호와 달리 이동 거리가 아무리 커도(빠른
    /// 낙하) 중간에 뭔가를 스치기만 해도 반드시 잡아낸다. CollisionMask=3(장애물+
    /// 지형)은 기존 Area3D collision_mask와 동일한 대상 — 플레이어는 기존
    /// OnBodyEntered와 같은 정책으로 무시(관통)한다.</summary>
    private bool TrySweepHit(Vector3 from, Vector3 to, out Vector3 hitPosition, out Node3D? hitBody)
    {
        var spaceState = GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(from, to);
        query.CollisionMask = 3;
        var hit = spaceState.IntersectRay(query);

        if (hit.Count == 0 || (hit["collider"].As<Node3D>() is { } collider && collider.IsInGroup("player")))
        {
            hitPosition = to;
            hitBody = null;
            return false;
        }

        hitPosition = hit["position"].AsVector3();
        hitBody = hit["collider"].As<Node3D>();
        return true;
    }

    private void Land()
    {
        _landed = true;
        _landedElapsed = 0f;
    }

    /// <summary>ExplosionRadius 안의 IDamageable이 하나라도 있으면 전부 데미지를
    /// 주고 스스로 사라진다. 아무도 없으면 아무 일도 안 하고 false.</summary>
    private bool TryDetonate()
    {
        bool hit = false;
        foreach (Node node in GetTree().GetNodesInGroup("damageable"))
        {
            if (node is not Node3D target)
                continue;
            if (target.GlobalPosition.DistanceTo(GlobalPosition) > ExplosionRadius)
                continue;
            if (target is IDamageable damageable)
            {
                damageable.TakeDamage(Damage, WeaponId);
                hit = true;
            }
        }

        if (hit)
        {
            ExplosionEffectSpawner.Spawn(this, GlobalPosition, ExplosionRadius);
            QueueFree();
        }
        return hit;
    }
}
