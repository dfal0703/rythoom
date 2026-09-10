using System;
using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 여러 EffectSpawner(ExplosionEffectSpawner, EnemyDeathEffectSpawner,
/// DamageNumberSpawner 등)가 공유하는 스폰 절차(정적 PackedScene 캐시 → Instantiate →
/// AddChild → GlobalPosition 설정 → 선택적 Configure)를 모아둔 공용 헬퍼. 각 스포너는
/// 자신의 public Spawn(...) 시그니처를 유지한 채 내부 구현만 이 헬퍼를 호출한다.
/// </summary>
internal static class EffectSpawnerHelper
{
    public static T SpawnAt<T>(Node caller, ref PackedScene? sceneCache, string scenePath,
        Vector3 position, Action<T>? configure = null) where T : Node3D
    {
        sceneCache ??= GD.Load<PackedScene>(scenePath);

        var instance = sceneCache.Instantiate<T>();
        configure?.Invoke(instance);
        // GlobalPosition은 트리에 들어간 뒤에 설정 — SkillCaster.FireShotgunPellets와 동일한
        // 이유(트리 밖 노드에 GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨).
        caller.GetTree().CurrentScene.AddChild(instance);
        instance.GlobalPosition = position;
        return instance;
    }
}
