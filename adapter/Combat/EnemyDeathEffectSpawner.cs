using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>EnemyDeathEffect(몬스터 사망 이펙트) 스폰 헬퍼 — DamageNumberSpawner와 같은 패턴.</summary>
public static class EnemyDeathEffectSpawner
{
    private static PackedScene? _scene;

    public static void Spawn(Node caller, Vector3 position)
    {
        _scene ??= GD.Load<PackedScene>("res://scenes/enemy_death_effect.tscn");

        var effect = _scene.Instantiate<DeathPuffEffect>();
        caller.GetTree().CurrentScene.AddChild(effect);
        effect.GlobalPosition = position;
    }
}
