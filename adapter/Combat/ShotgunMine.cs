using Godot;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 산탄 지뢰(콤보 "지뢰탄" — shotgun_mine) 펠릿 하나. 일반 Projectile과 달리
/// 뭔가에 부딪혀도 바로 사라지지 않는다:
/// 1) 날아가다 적을 직접 맞히면 그 자리에서 즉시 터진다.
/// 2) 지형/장애물처럼 데미지를 못 주는 걸 맞으면 그 자리에 "착지"해서 잠깐
///    (ArmDelaySeconds) 뒤 무장된 지뢰로 바뀐다. 무장된 뒤 적이 ExplosionRadius
///    안으로 들어오면 그 순간 터진다. 아무도 안 걸리면 LingerSeconds 뒤 그냥
///    사라진다(맵에 지뢰가 무한정 쌓이지 않도록).
/// 3) 아무것도 못 맞힌 채 MaxFlightSeconds가 지나면 착지하지 않고 QueueFree로
///    조용히 사라진다 — "착지"는 오직 실제로 뭔가에 부딪혔을 때만 일어난다.
///
/// 무장 후 폭발 판정은 Area3D 겹침이 아니라 "damageable" 그룹 전체와의 거리
/// 계산으로 한다 — 콜리전 모양을 매 순간 늘렸다 줄였다 하면 물리 갱신이 한
/// 프레임 늦게 반영될 수 있어서, 판정 자체를 순수 수학(거리 비교)으로 한다.
///
/// 터질 때 ExplosionEffectSpawner로 짧은 폭발 플래시를 남긴다 — 실제 반경
/// (ExplosionRadius)만큼 크기를 맞춰서 데미지 범위와 시각 효과가 일치하게 한다.
///
/// 스킬 강화에 따라 Configure가 폭발 반경과 여진 배율(AftershockMultiplier)을 정해준다. 여진
/// 배율이 0보다 크면 첫 폭발 뒤 AftershockDelaySeconds 만큼 사라지지 않고 숨어 있다가 같은
/// 자리에서 AftershockRadiusMultiplier배 넓은 폭발을 피해 배율만큼으로 한 번 더 일으킨다.
/// 각 지뢰의 첫 폭발은 한 번만 일어난다(_detonated).
///
/// shotgun_mine.tscn의 collision_mask는 3(장애물+지형)이다 — 기본값 1(장애물만)
/// 로는 ProceduralArena.TerrainCollisionLayer(=2)의 지형 바닥을 감지하지 못해
/// 지뢰가 땅을 그냥 통과해버린다.
///
/// 비행 중 충돌 감지는 Area3D.BodyEntered(겹침 신호)가 아니라 매 프레임
/// TrySweepHit로 그 프레임에 움직일 구간을 레이캐스트로 미리 스캔하는 방식이다 —
/// 겹침 신호는 그 물리 프레임에 실제로 겹쳐 있어야만 발동하는 이산적 검사라,
/// 낙하 속도가 커질수록(포물선 낙하 후반) 한 프레임 이동 거리가 얇은 지형
/// 콜리전을 완전히 통과해버려 감지를 놓칠 수 있다.
///
/// 직선 등속 비행에 중력(FallGravity)을 더해 포물선 궤적으로 날아간다 — 비행
/// 시작 시 Direction×Speed를 초기 속도로 삼고, 매 프레임 Velocity.Y에서
/// FallGravity×delta를 깎는다. FallGravity는 일반 캐릭터 중력보다 크게 잡아
/// 사실적인 낙하가 아니라 의도적으로 과장된, 빠르게 떨어지는 박격포탄 같은
/// 느낌을 낸다.
/// </summary>
public partial class ShotgunMine : Area3D
{
    [Export] public float Speed = 26f;
    /// <summary>포물선 낙하 가속도 — 일반 캐릭터 중력(20)보다 크게 잡아서 지뢰가
    /// 빠르게 뚝 떨어지는 느낌을 낸다.</summary>
    [Export] public float FallGravity = 30f;
    /// <summary>이 시간 안에 아무것도 못 맞히면 착지하지 않고 그냥 사라진다
    /// (QueueFree).</summary>
    [Export] public float MaxFlightSeconds = 2.0f;
    [Export] public float ArmDelaySeconds = 0.35f;
    /// <summary>착지 후 아무도 안 걸렸을 때 스스로 사라지기까지의 시간.</summary>
    [Export] public float LingerSeconds = 24f;
    [Export] public float ExplosionRadius = 1.5f;
    [Export] public NodePath IconPath = "Icon";

    private static readonly Color MineColor = new(0.85f, 0.1f, 0.1f);

    /// <summary>여진이 일어나기까지의 지연(초).</summary>
    [Export] public float AftershockDelaySeconds = (float)SkillEnhancementEffects.MineAftershockDelaySeconds;

    /// <summary>여진 폭발 반경이 첫 폭발 반경의 몇 배인지.</summary>
    [Export] public float AftershockRadiusMultiplier = (float)SkillEnhancementEffects.MineAftershockRadiusMultiplier;

    public Vector3 Direction { get; private set; } = Vector3.Forward;
    public double Damage { get; private set; }
    public string WeaponId { get; private set; } = "";

    /// <summary>여진 폭발의 피해 배율(첫 폭발 대비) — 0이면 여진 없음.</summary>
    public double AftershockMultiplier { get; private set; }

    /// <summary>무장 후 폭발 판정(damageable 그룹 전체 스캔)을 몇 물리 프레임마다
    /// 한 번씩만 하도록 완화한 값 — 지뢰 수 × 몬스터 수만큼 매 프레임 스캔하는
    /// 비용을 줄이면서도 "밟으면 터짐" 체감에는 차이가 없는 수준(4프레임, 60fps
    /// 기준 약 67ms).</summary>
    private const int DetonateScanIntervalFrames = 4;

    private Vector3 _velocity;
    private float _flightElapsed;
    private bool _landed;
    private float _landedElapsed;
    private bool _armed;
    private int _detonateScanCounter;
    private bool _detonated;
    /// <summary>0 이상이면 여진 대기 중 — 남은 시간(초). 음수면 대기 아님.</summary>
    private float _aftershockCountdown = -1f;

    public void Configure(Vector3 direction, double damage, string weaponId,
        float? explosionRadius = null, double aftershockMultiplier = 0.0, float speedMultiplier = 1f)
    {
        Speed *= speedMultiplier;
        Direction = direction.Normalized();
        Damage = damage;
        WeaponId = weaponId;
        if (explosionRadius is { } radius)
            ExplosionRadius = radius;
        AftershockMultiplier = aftershockMultiplier;
    }

    public override void _Ready()
    {
        _velocity = Direction * Speed;

        if (HasNode(IconPath) && GetNode(IconPath) is Sprite3D icon)
            SpriteBillboard.ApplyTo(icon, PlaceholderSprite.OrbTexture, MineColor);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_detonated)
        {
            if (_aftershockCountdown >= 0f)
            {
                _aftershockCountdown -= (float)delta;
                if (_aftershockCountdown < 0f)
                    Aftershock();
            }
            return;
        }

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

        if (hit.Count == 0 || (hit["collider"].As<Node3D>() is { } collider && collider.IsInGroup(Groups.Player)))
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
        bool hit = DamageTargetsInRadius(ExplosionRadius, Damage);
        if (hit)
            Detonate();
        return hit;
    }

    /// <summary>radius 안의 IDamageable 전부에 damage를 주고, 하나라도 줬는지 반환.</summary>
    private bool DamageTargetsInRadius(float radius, double damage)
    {
        bool hit = false;
        foreach (Node node in GetTree().GetNodesInGroup(Groups.Damageable))
        {
            if (node is not Node3D target)
                continue;
            if (target.GlobalPosition.DistanceTo(GlobalPosition) > radius)
                continue;
            if (target is IDamageable damageable)
            {
                damageable.TakeDamage(damage, WeaponId);
                hit = true;
            }
        }
        return hit;
    }

    /// <summary>폭발 플래시를 남기고, 여진이 있으면 숨어서 기다리고 없으면 사라진다. 이미 터졌으면 아무 일도
    /// 안 한다.</summary>
    private void Detonate()
    {
        if (_detonated)
            return;
        _detonated = true;

        ExplosionEffectSpawner.Spawn(this, GlobalPosition, ExplosionRadius);
        if (AftershockMultiplier <= 0.0)
        {
            QueueFree();
            return;
        }

        _aftershockCountdown = AftershockDelaySeconds;
        Visible = false;
    }

    /// <summary>여진 — 같은 자리에서 더 넓은 폭발이 피해 배율만큼으로 한 번 더 일어나고 사라진다.</summary>
    private void Aftershock()
    {
        float radius = ExplosionRadius * AftershockRadiusMultiplier;
        DamageTargetsInRadius(radius, Damage * AftershockMultiplier);
        ExplosionEffectSpawner.Spawn(this, GlobalPosition, radius);
        QueueFree();
    }
}
