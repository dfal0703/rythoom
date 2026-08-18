using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>HitSparkEffect(산탄총 피격 불똥) 스폰 헬퍼 — DamageNumberSpawner와 같은 패턴.</summary>
public static class HitSparkEffectSpawner
{
    private static PackedScene? _scene;

    public static void Spawn(Node caller, Vector3 position)
    {
        _scene ??= GD.Load<PackedScene>("res://scenes/hit_spark_effect.tscn");

        var effect = _scene.Instantiate<ShardBurstEffect>();
        caller.GetTree().CurrentScene.AddChild(effect);
        effect.GlobalPosition = position;
    }
}
