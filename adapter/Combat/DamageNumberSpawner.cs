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
        _scene ??= GD.Load<PackedScene>("res://scenes/damage_number.tscn");

        var number = _scene.Instantiate<DamageNumber>();
        number.Configure(amount, elementId);
        // GlobalPosition은 트리에 들어간 뒤에 설정 — SkillCaster.FireShotgunPellets와 동일한
        // 이유(트리 밖 노드에 GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨).
        caller.GetTree().CurrentScene.AddChild(number);
        number.GlobalPosition = position + new Vector3(
            (GD.Randf() - 0.5f) * 0.3f, 0f, (GD.Randf() - 0.5f) * 0.3f);
    }
}
