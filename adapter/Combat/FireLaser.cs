using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 불 레이저 스킬 이펙트. 시전자의 카메라(Camera3D)의 자식으로 붙어서 정면(-Z)
/// 방향으로만 뻗는 긴 막대 형태로 나타난다 — 카메라 위치에서 정확히 16m 앞까지만
/// 닿고, 끝단에 작은 구체 마커(EndMarker)를 달아서 사거리가 어디서 끝나는지 한눈에
/// 가늠할 수 있게 했다. 별도 자전 로직은 없다 — 카메라가 마우스 좌우(Y축)뿐 아니라
/// 상하(피치)로도 도는 걸 자식인 이 노드가 그대로 따라가는 것 자체가 "조준선을
/// 따라 자유롭게 움직인다"의 구현. 카메라는 플레이어 몸(CharacterBody3D, "player"
/// 그룹)의 자식이라 GetParent()로는 몸을 바로 못 찾으므로, 시전자 자신을 틱 데미지
/// 대상에서 제외할 땐 그룹으로 판별한다(ShouldDamage). 나머지 틱 로직은
/// TickDamageEffect 공통 골격 그대로.
/// </summary>
public partial class FireLaser : TickDamageEffect
{
    protected override bool ShouldDamage(Node3D body) => !body.IsInGroup("player");
}
