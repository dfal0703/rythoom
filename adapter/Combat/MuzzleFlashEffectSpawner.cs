using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// MuzzleFlashEffect 스폰 헬퍼 — 총구(muzzlePoint) 노드의 "자식"으로 직접 붙인다.
/// 예전엔 스폰 순간의 월드 좌표에 고정해뒀는데(EffectSpawnerHelper.SpawnAt), 그
/// 순간 이후 플레이어가 움직이면 총구는 화면 안에서 계속 움직이는데 화염은 그
/// 자리에 남아 뒤처져 보이는 문제가 있었다. 자식으로 붙이면 카메라/반동 애니메이션
/// 전부와 완전히 같이 움직인다. 방향(direction)은 더 안 받는다 — 이펙트가 이제
/// 빌보드 머티리얼이라 항상 카메라를 보므로 orientation을 맞출 필요가 없다.
/// </summary>
public static class MuzzleFlashEffectSpawner
{
    private static PackedScene? _scene;

    /// <summary>총구 지점 그 자체보다 살짝 더 앞(-Z, 총구가 향하는 방향)에 스폰해서
    /// 총열 메쉬와 겹쳐 보이지 않게 한다.</summary>
    private const float ForwardOffset = 0.08f;

    public static void Spawn(Node3D muzzlePoint)
    {
        _scene ??= GD.Load<PackedScene>("res://scenes/muzzle_flash_effect.tscn");
        var instance = _scene.Instantiate<Node3D>();
        instance.Position = new Vector3(0f, 0f, -ForwardOffset);
        muzzlePoint.AddChild(instance);
    }
}
