using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// OverheatSmokeEffect 스폰 헬퍼 — MuzzleFlashEffect처럼 총구(muzzlePoint) 노드의
/// 자식으로 붙인다. 씬 루트에 월드 좌표로 스폰했더니 이동 중 뒤로 흩뿌려진 것처럼
/// 남아 부자연스러웠다 — 총구 자식으로 붙이면 플레이어가 움직여도 연기가 총과
/// 함께 이동하고, OverheatSmokeEffect가 매 프레임 더하는 상승/흔들림만 그 위에
/// 자연스럽게 얹힌다. 별도 .tscn 없이 OverheatSmokeEffect(Sprite3D) 인스턴스를
/// 코드로 직접 만든다 — 자식 노드가 필요 없는 단순 빌보드라서.
/// </summary>
public static class OverheatSmokeEffectSpawner
{
    public static void Spawn(Node3D muzzlePoint)
    {
        var puff = new OverheatSmokeEffect();
        muzzlePoint.AddChild(puff);
    }
}
