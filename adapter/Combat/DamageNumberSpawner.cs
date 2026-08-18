using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// IDamageable 구현체가 TakeDamage에서 한 줄로 호출하는 데미지 플로팅 텍스트 스폰
/// 헬퍼. 적 시스템이 생겨도 이 한 줄만 재사용하면 되게 하려고 SandbagDummy 밖으로
/// 뺐다. 씬 로드는 정적으로 캐싱해서 매 피격마다 디스크 접근이 없게 한다.
/// </summary>
public static class DamageNumberSpawner
{
    private static PackedScene? _scene;

    public static void Spawn(Node caller, Vector3 position, double amount, string elementId)
    {
        Vector3 jitteredPosition = position + new Vector3(
            (GD.Randf() - 0.5f) * 0.3f, 0f, (GD.Randf() - 0.5f) * 0.3f);
        EffectSpawnerHelper.SpawnAt<DamageNumber>(caller, ref _scene,
            "res://scenes/damage_number.tscn", jitteredPosition, n => n.Configure(amount, elementId));
    }
}
