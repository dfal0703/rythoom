using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// MuzzleFlashEffect 스폰 헬퍼 — ExplosionEffectSpawner와 같은 패턴(씬 로드를 정적으로
/// 캐싱). direction은 이펙트의 -Z가 그 방향을 향하도록 회전만 맞추는 데 쓴다(위치는
/// 그대로 총구 지점).
/// </summary>
public static class MuzzleFlashEffectSpawner
{
    private static PackedScene? _scene;

    public static void Spawn(Node caller, Vector3 position, Vector3 direction) =>
        EffectSpawnerHelper.SpawnAt<MuzzleFlashEffect>(caller, ref _scene,
            "res://scenes/muzzle_flash_effect.tscn", position,
            e => e.Basis = Basis.LookingAt(direction, Vector3.Up));
}
