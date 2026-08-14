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
/// </summary>
public partial class Projectile : Area3D
{
    [Export] public float Speed = 45f;
    [Export] public float MaxLifetime = 3f;
    [Export] public NodePath IconPath = "Icon";
    [Export] public float BurningFlickerSeconds = 0.12f;

    private static readonly Color BurningColorA = new(1f, 0.5f, 0.08f);
    private static readonly Color BurningColorB = new(1f, 0.82f, 0.25f);

    public Vector3 Direction { get; private set; } = Vector3.Forward;
    public double Damage { get; private set; }
    public string ElementId { get; private set; } = "";
    public bool Burning { get; private set; }

    private float _elapsed;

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
        GlobalPosition += Direction * Speed * (float)delta;

        _elapsed += (float)delta;
        if (_elapsed >= MaxLifetime)
            QueueFree();
    }

    private void OnBodyEntered(Node3D body)
    {
        if (body.IsInGroup("player"))
            return;

        if (body is IDamageable target)
            target.TakeDamage(Damage, ElementId);

        QueueFree();
    }
}
