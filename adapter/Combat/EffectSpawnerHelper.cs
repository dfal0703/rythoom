using System;
using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// ExplosionEffectSpawner/ShockwaveEffectSpawner/HitSparkEffectSpawner/
/// EnemyDeathEffectSpawner/SpeechBubbleSpawner/DamageNumberSpawner가 전부 똑같이
/// 반복하던 구조(정적 PackedScene 캐시 → Instantiate → AddChild → GlobalPosition
/// 설정 → 선택적 Configure)를 하나로 합친 공용 헬퍼(2026-08-18 리팩토링). 각
/// 스포너의 public Spawn(...) 시그니처는 호출부(SkillCaster, Enemy.cs, ShotgunMine
/// 등)를 안 건드리기 위해 그대로 두고, 내부 구현만 이 헬퍼를 호출하도록 바꿨다.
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
