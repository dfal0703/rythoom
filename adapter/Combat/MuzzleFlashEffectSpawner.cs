using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// MuzzleFlashEffect 스폰 헬퍼 — 총구(muzzlePoint) 노드의 자식으로 직접 붙여서
/// 카메라/반동 애니메이션과 완전히 같이 움직이게 한다. 이펙트가 빌보드
/// 머티리얼이라 항상 카메라를 보므로 방향(direction) 인자는 받지 않는다.
/// </summary>
public static class MuzzleFlashEffectSpawner
{
    private static PackedScene? _scene;

    /// <summary>총구 지점 그 자체보다 살짝 더 앞(-Z, 총구가 향하는 방향)에 스폰해서
    /// 총열 메쉬와 겹쳐 보이지 않게 한다.</summary>
    private const float ForwardOffset = 0.14f;

    /// <summary>scale(기본 1)을 1보다 크게 주면 더 크고 오래 남는 화염을 낸다 —
    /// 차지 공격/산탄 난사처럼 발사가 "더 돋보여야" 하는 경우에 쓴다
    /// (SkillCaster.TriggerFireEffects 참고).</summary>
    public static void Spawn(Node3D muzzlePoint, float scale = 1f)
    {
        _scene ??= GD.Load<PackedScene>("res://scenes/muzzle_flash_effect.tscn");
        var instance = _scene.Instantiate<MuzzleFlashEffect>();
        instance.SetScale(scale);
        instance.Position = new Vector3(0f, 0f, -ForwardOffset);
        muzzlePoint.AddChild(instance);
    }
}
