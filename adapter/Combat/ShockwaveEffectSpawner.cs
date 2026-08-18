using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// ShockwaveEffect 스폰 헬퍼 — ExplosionEffectSpawner와 같은 패턴(씬 로드를 정적으로
/// 캐싱해서 매 발동마다 디스크 접근이 없게 함). 지금은 "충격탄"(SkillCaster.
/// ActivateShotgunImpact)이 유일한 호출자.
/// </summary>
public static class ShockwaveEffectSpawner
{
    private static PackedScene? _scene;

    public static void Spawn(Node caller, Vector3 position, float radius) =>
        EffectSpawnerHelper.SpawnAt<ShockwaveEffect>(caller, ref _scene,
            "res://scenes/shockwave_effect.tscn", position, e => e.SetRadius(radius));
}
