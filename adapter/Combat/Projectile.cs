using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 원소 투사체. PlayerCombat이 생성 직후 Configure로 방향/데미지/원소를 넣어준다.
/// 직선으로 날아가다 IDamageable을 가진 물리 바디와 겹치면 데미지를 적용하고 사라짐.
/// Area3D 기반 겹침 판정이라 얇은 벽은 그냥 통과함 — 벽 충돌이 필요해지면
/// 이동 방식을 레이캐스트 기반으로 바꿀 것.
///
/// burning(2026-08-14 사용자 요청, "산탄 난사" 스킬 — 지속시간 동안 자동 발사되는
/// 탄에 불타오르는 듯한 이펙트)이 true면 원소색 대신 불꽃색으로 칠하고, 두 불꽃색
/// 사이를 왕복하는 Tween으로 깜빡이는 느낌을 낸다 — 이 노드(Projectile)에 바인딩된
/// 트윈이라 QueueFree되면 같이 정리된다.
///
/// 산탄총 피격 불똥(2026-08-18 사용자 요청)은 여기(OnBodyEntered)에서 이
/// Projectile 자신의 GlobalPosition으로 스폰한다 — 처음엔 맞은 대상(Enemy 등)의
/// TakeDamage 안에서 몸통 기준 고정 오프셋(예: 위로 1m)에 띄웠는데, "불똥이 실제
/// 피격 지점에 일어나야지. y축이 조금 어긋나있어"라는 피드백을 받았다 — 대상의
/// 몸통 크기/자세와 무관하게 항상 정확한 건, 탄이 실제로 부딪힌 그 순간의 위치뿐
/// (Area3D 겹침 판정이라 완벽한 충돌 지점은 아니지만, 몸통 기준 고정 오프셋보다는
/// 훨씬 정확하다).
///
/// 재수정(2026-08-18, "산탄총 공격 아직 어색함. 더 내려" — 확인해보니 "공격
/// 이펙트"=불똥 얘기였음): 플레이어가 카메라 정면(대략 눈높이)으로 탄을 쏘다
/// 보니, 몬스터 몸통(EnemyPushHeight 기준 중심 0.5~0.7m 근처)보다 위쪽 — 머리
/// 근처 — 에서 겹침이 잡히는 경우가 많아 불똥이 계속 위쪽에서만 터지는 것처럼
/// 보였다. 데미지 판정 자체(TakeDamage 호출 지점)는 안 건드리고, 불똥이 스폰될
/// 위치에만 SparkVerticalOffset만큼 아래로 내려서 시각적으로 몸통에 더 가깝게
/// 붙인다.
/// </summary>
public partial class Projectile : Area3D
{
    [Export] public float Speed = 45f;
    [Export] public float MaxLifetime = 3f;
    /// <summary>2026-08-18 사용자 요청: "산탄총알 너무 멀리까지 날아가. 중거리
    /// 정도 날아가면 사라지게 해줘.(단, 지뢰탄은 예외)" — 산탄 펠릿(이 클래스)이
    /// 날아간 실제 거리가 이 값을 넘으면 사라진다. 지뢰탄(ShotgunMine)은 완전히
    /// 별개의 클래스라 이 변경의 영향을 받지 않는다.</summary>
    [Export] public float MaxRange = 30f;
    [Export] public NodePath IconPath = "Icon";
    [Export] public float BurningFlickerSeconds = 0.12f;
    [Export] public float SparkVerticalOffset = 0.35f;

    private static readonly Color BurningColorA = new(1f, 0.5f, 0.08f);
    private static readonly Color BurningColorB = new(1f, 0.82f, 0.25f);

    public Vector3 Direction { get; private set; } = Vector3.Forward;
    public double Damage { get; private set; }
    public string ElementId { get; private set; } = "";
    public bool Burning { get; private set; }

    private float _elapsed;
    private float _traveledDistance;

    public void Configure(Vector3 direction, double damage, string elementId, bool burning = false)
    {
        Direction = direction.Normalized();
        Damage = damage;
        ElementId = elementId;
        Burning = burning;
    }

    public override void _Ready()
    {
        BodyEntered += OnBodyEntered;

        if (!HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
            return;

        if (Burning)
        {
            SpriteBillboard.ApplyTo(icon, PlaceholderSprite.OrbTexture, BurningColorA);
            StartBurningFlicker(icon);
        }
        else
        {
            SpriteBillboard.ApplyTo(icon, PlaceholderSprite.OrbTexture, ElementColor.For(ElementId));
        }
    }

    private void StartBurningFlicker(Sprite3D icon)
    {
        var tween = CreateTween();
        tween.SetLoops();
        tween.TweenProperty(icon, "modulate", BurningColorB, BurningFlickerSeconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        tween.TweenProperty(icon, "modulate", BurningColorA, BurningFlickerSeconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
    }

    public override void _PhysicsProcess(double delta)
    {
        float step = Speed * (float)delta;
        GlobalPosition += Direction * step;
        _traveledDistance += step;

        _elapsed += (float)delta;
        if (_elapsed >= MaxLifetime || _traveledDistance >= MaxRange)
            QueueFree();
    }

    private const string ShotgunWeaponId = "shotgun";

    private void OnBodyEntered(Node3D body)
    {
        if (body.IsInGroup("player"))
            return;

        if (body is IDamageable target)
        {
            target.TakeDamage(Damage, ElementId);
            if (ElementId == ShotgunWeaponId)
                HitSparkEffectSpawner.Spawn(this, GlobalPosition + Vector3.Down * SparkVerticalOffset);
        }

        QueueFree();
    }
}
