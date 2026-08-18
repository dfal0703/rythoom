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

    public static void Spawn(Node caller, Vector3 position, float radius) =>
        EffectSpawnerHelper.SpawnAt<ExplosionEffect>(caller, ref _scene,
            "res://scenes/explosion_effect.tscn", position, e => e.SetRadius(radius));
}
