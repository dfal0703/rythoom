using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// InputBuffer가 "지금 플레이어가 제단 앞에 서 있는지"를 알기 위한 최소 인터페이스.
/// Altar.cs가 구현. 플레이어가 제단 트리거 안에 있는 동안은 좌/우클릭이 전투 콤보 대신
/// 이쪽으로 라우팅된다.
/// </summary>
public interface IAltar
{
    void AssignElement(ClickInput click);
}
