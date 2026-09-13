using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 과열 재장전 중 총구에서 피어오르는 연기 한 뭉치 — PlaceholderSprite.OrbTexture를
/// 회색으로 틴트한 빌보드 하나가 위로 떠오르며 커지고 옅어지다 사라진다. 매번 새로
/// 스폰해서(OverheatSmokeEffectSpawner) 겹쳐 쌓이게 하는 방식 — Projectile/
/// ShellCasingEjectEffect처럼 스스로 수명을 관리하고 QueueFree된다.
/// </summary>
public partial class OverheatSmokeEffect : Sprite3D
{
    [Export] public float RiseSpeed = 0.45f;
    [Export] public float SwayAmount = 0.12f;
    [Export] public float SwaySpeed = 2.5f;
    [Export] public float Lifetime = 1.0f;
    [Export] public float StartScale = 0.12f;
    [Export] public float EndScale = 0.4f;
    [Export] public float MaxAlpha = 0.55f;
    [Export] public Color SmokeColor = new(0.55f, 0.55f, 0.58f);

    private float _elapsed;
    private float _swayPhase;

    public override void _Ready()
    {
        SpriteBillboard.ApplyTo(this, PlaceholderSprite.OrbTexture, SmokeColor with { A = 0f });
        Scale = Vector3.One * StartScale;
        _swayPhase = (float)GD.RandRange(0.0, Mathf.Tau);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _elapsed += dt;
        float t = Mathf.Clamp(_elapsed / Lifetime, 0f, 1f);

        GlobalPosition += new Vector3(Mathf.Sin(_elapsed * SwaySpeed + _swayPhase) * SwayAmount * dt, RiseSpeed * dt, 0f);
        Scale = Vector3.One * Mathf.Lerp(StartScale, EndScale, t);

        // 빠르게 나타났다(전체 수명의 15%) 서서히 옅어지며 사라진다.
        float alpha = t < 0.15f ? t / 0.15f * MaxAlpha : MaxAlpha * (1f - (t - 0.15f) / 0.85f);
        Modulate = SmokeColor with { A = alpha };

        if (t >= 1f)
            QueueFree();
    }
}
