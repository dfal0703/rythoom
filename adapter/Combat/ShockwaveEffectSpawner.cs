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

    public static void Spawn(Node caller, Vector3 position, float radius)
    {
        _scene ??= GD.Load<PackedScene>("res://scenes/shockwave_effect.tscn");

        var effect = _scene.Instantiate<ShockwaveEffect>();
        effect.SetRadius(radius);
        // GlobalPosition은 트리에 들어간 뒤에 설정 — SkillCaster.FireShotgunPellets와 동일한
        // 이유(트리 밖 노드에 GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨).
        caller.GetTree().CurrentScene.AddChild(effect);
        effect.GlobalPosition = position;
    }
}
