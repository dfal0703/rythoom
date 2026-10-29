using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// IDamageable 구현체가 TakeDamage에서 한 줄로 호출하는 데미지 플로팅 텍스트 스폰
/// 헬퍼. 여러 곳에서 재사용 가능하도록 분리되어 있다. 씬 로드는 정적으로 캐싱해서
/// 매 피격마다 디스크 접근이 없게 한다. 살아 있는 숫자가 MaxLiveNumbers개에 이르면 새 숫자는
/// 띄우지 않는다 — 몬스터가 많을 때 범위 공격 한 번에 수백 개가 동시에 떠 프레임이 늘어지는 걸
/// 막는 상한이고, 그 정도로 겹치면 어차피 읽을 수 없다.
/// </summary>
public static class DamageNumberSpawner
{
	public const int MaxLiveNumbers = 40;

	private static PackedScene? _scene;

	public static void Spawn(Node caller, Vector3 position, double amount, string elementId, bool crit = false)
	{
		if (DamageNumber.LiveCount >= MaxLiveNumbers)
			return;

		Vector3 jitteredPosition = position + new Vector3(
			(GD.Randf() - 0.5f) * 0.3f, 0f, (GD.Randf() - 0.5f) * 0.3f);
		EffectSpawnerHelper.SpawnAt<DamageNumber>(caller, ref _scene,
			"res://scenes/damage_number.tscn", jitteredPosition, n => n.Configure(amount, elementId, crit));
	}
}
