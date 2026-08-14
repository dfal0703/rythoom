namespace Rythoom.Adapter.Lobby;

/// <summary>
/// InputBuffer가 "지금 플레이어가 제단 앞에 서 있는지"를 알기 위한 최소 인터페이스.
/// Altar.cs가 구현. 플레이어가 제단 트리거 안에 있는 동안은 좌/우클릭 아무거나 눌러도
/// 이 제단의 무기를 장착한다 — 예전 원소 제단처럼 손을 구분해 할당하지 않는다(장비는
/// 이제 하나뿐이라 어느 버튼을 눌렀는지가 중요하지 않다).
/// </summary>
public interface IAltar
{
    void Equip();
}
