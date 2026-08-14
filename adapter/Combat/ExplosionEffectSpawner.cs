using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// ExplosionEffect 스폰 헬퍼 — DamageNumberSpawner와 같은 패턴(씬 로드를 정적으로
/// 캐싱해서 매 폭발마다 디스크 접근이 없게 함). 지금은 ShotgunMine이 유일한
/// 호출자지만, 나중에 다른 폭발형 스킬이 생겨도 이 한 줄만 재사용하면 된다.
/// </summary>
public static class ExplosionEffectSpawner
{
    private static PackedScene? _scene;

    public static void Spawn(Node caller, Vector3 position, float radius)
    {
        _scene ??= GD.Load<PackedScene>("res://scenes/explosion_effect.tscn");

        var effect = _scene.Instantiate<ExplosionEffect>();
        effect.SetRadius(radius);
        // GlobalPosition은 트리에 들어간 뒤에 설정 — SkillCaster.FireShotgunPellets와 동일한
        // 이유(트리 밖 노드에 GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨).
        caller.GetTree().CurrentScene.AddChild(effect);
        effect.GlobalPosition = position;
    }
}
