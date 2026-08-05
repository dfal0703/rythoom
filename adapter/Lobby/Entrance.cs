using Godot;

namespace Rythoom.Adapter.Lobby;

/// <summary>입구. 플레이어와 충돌하면 다음 씬(현재는 battlemap1)으로 전환.</summary>
public partial class Entrance : Area3D
{
    [Export] public string NextScenePath = "res://scenes/battlemap1.tscn";

    public override void _Ready()
    {
        BodyEntered += OnBodyEntered;
    }

    private void OnBodyEntered(Node3D body)
    {
        if (!body.IsInGroup("player"))
            return;
        GD.Print($"[Entrance] 입장 -> {NextScenePath}");
        GetTree().ChangeSceneToFile(NextScenePath);
    }
}
