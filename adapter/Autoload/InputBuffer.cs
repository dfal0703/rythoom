using Godot;
using Rythoom.Adapter.Lobby;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 좌/우클릭 입력을 감지해 원소 ID로 변환하는 Autoload. 클릭 -> 원소 ID 매핑은
/// GameManager의 로드아웃을 참조한다. 제단 앞에 있으면 클릭이 전투 대신 원소
/// 할당으로 라우팅되고, 아니면 ElementInput 시그널을 쏴서 PlayerCombat이
/// 판정/콤보를 처리한다.
/// </summary>
public partial class InputBuffer : Node
{
    private IAltar? _activeAltar;

    [Signal]
    public delegate void ElementInputEventHandler(string elementId);

    /// <summary>Altar.cs가 플레이어 진입/이탈 시 호출. 활성 제단이 있으면 클릭이
    /// 전투 콤보 대신 원소 할당으로 라우팅된다.</summary>
    public void SetActiveAltar(IAltar altar) => _activeAltar = altar;

    public void ClearActiveAltar(IAltar altar)
    {
        if (ReferenceEquals(_activeAltar, altar))
            _activeAltar = null;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { Pressed: true } mb)
            return;

        var click = mb.ButtonIndex switch
        {
            MouseButton.Left => ClickInput.Left,
            MouseButton.Right => ClickInput.Right,
            _ => (ClickInput?)null,
        };
        if (click is null)
            return;

        if (_activeAltar is not null)
        {
            _activeAltar.AssignElement(click.Value);
            return;
        }

        var gameManager = GetNode<GameManager>("/root/GameManager");
        string? elementId = click == ClickInput.Left
            ? gameManager.LeftElementId
            : gameManager.RightElementId;
        if (elementId is null)
            return;

        EmitSignal(SignalName.ElementInput, elementId);
    }
}
