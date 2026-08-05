using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Lobby;

public partial class LobbyRoot : Node3D
{
    public override void _Ready()
    {
        GetNode<GameManager>("/root/GameManager").TransitionTo(GameFlowState.Lobby);
    }
}
