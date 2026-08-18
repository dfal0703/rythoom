using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>SpeechBubble 스폰 헬퍼 — DamageNumberSpawner와 같은 패턴.</summary>
public static class SpeechBubbleSpawner
{
    private static PackedScene? _scene;

    public static void Spawn(Node caller, Vector3 position, string text) =>
        EffectSpawnerHelper.SpawnAt<SpeechBubble>(caller, ref _scene,
            "res://scenes/speech_bubble.tscn", position, i => i.Configure(text));
}
