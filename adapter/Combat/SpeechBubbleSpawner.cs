using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>SpeechBubble 스폰 헬퍼 — DamageNumberSpawner와 같은 패턴.</summary>
public static class SpeechBubbleSpawner
{
    private static PackedScene? _scene;

    public static void Spawn(Node caller, Vector3 position, string text)
    {
        _scene ??= GD.Load<PackedScene>("res://scenes/speech_bubble.tscn");

        var instance = _scene.Instantiate<SpeechBubble>();
        instance.Configure(text);
        caller.GetTree().CurrentScene.AddChild(instance);
        instance.GlobalPosition = position;
    }
}
