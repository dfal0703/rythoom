using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 불 레이저 스킬 이펙트. 시전자(FpsController)의 자식으로 붙어서 정면(-Z) 방향으로만
/// 뻗는 긴 막대 형태로 나타난다 — 플레이어 위치에서 정확히 16m 앞까지만 닿고, 끝단에
/// 작은 구체 마커(EndMarker)를 달아서 사거리가 어디서 끝나는지 한눈에 가늠할 수 있게
/// 했다. 별도 자전 로직은 없다 — 부모(FpsController)가 마우스 시점으로 자기 Y축을 돌릴
/// 때 자식인 이 노드도 그대로 따라 도는 것 자체가 "회전 가능"의 구현: 플레이어가
/// 고개를 돌리는 대로 레이저가 그 방향을 따라 휩쓴다. 시전자 자신은 부모 노드이므로
/// 틱 데미지 대상에서 제외(ShouldDamage). 나머지 틱 로직은 TickDamageEffect 공통
/// 골격 그대로.
/// </summary>
public partial class FireLaser : TickDamageEffect
{
    protected override bool ShouldDamage(Node3D body) => body != GetParent();
}
