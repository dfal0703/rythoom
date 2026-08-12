using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 원소 투사체. PlayerCombat이 생성 직후 Configure로 방향/데미지/원소를 넣어준다.
/// 직선으로 날아가다 IDamageable을 가진 물리 바디와 겹치면 데미지를 적용하고 사라짐.
/// Area3D 기반 겹침 판정이라 얇은 벽은 그냥 통과함 — 벽 충돌이 필요해지면
/// 이동 방식을 레이캐스트 기반으로 바꿀 것.
/// </summary>
public partial class Projectile : Area3D
{
    [Export] public float Speed = 45f;
    [Export] public float MaxLifetime = 3f;
    [Export] public NodePath IconPath = "Icon";

    public Vector3 Direction { get; private set; } = Vector3.Forward;
    public double Damage { get; private set; }
    public string ElementId { get; private set; } = "";

    private float _elapsed;

    public void Configure(Vector3 direction, double damage, string elementId)
    {
        Direction = direction.Normalized();
        Damage = damage;
        ElementId = elementId;
    }

    public override void _Ready()
    {
        BodyEntered += OnBodyEntered;

        if (HasNode(IconPath) && GetNode(IconPath) is Sprite3D icon)
        {
            icon.Texture = PlaceholderSprite.OrbTexture;
            icon.Modulate = ElementColor.For(ElementId);
            icon.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
            icon.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
            icon.Shaded = false;
        }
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
