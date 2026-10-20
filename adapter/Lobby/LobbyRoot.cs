using Godot;
using Rythoom.Adapter.Audio;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 로비에서도 리듬 UI(RhythmRing)가 돌아가도록 Conductor를 켜둔다. 전투처럼 판정에
/// 쓰이진 않지만, 제단에서 무기를 고를 때마다 실효 BPM(GameManager.ComputeEffectiveBpm,
/// 무기마다 다름)이 바뀌는 걸 링 속도로 미리 보여줘서 "이 무기면 이런 템포"를
/// 감으로 느끼게 해준다. 로비에는 배경음악 없이 메트로놈 소리만 낸다 — 무기 음악은 전투
/// 입장 이후(AudioDirector)에 시작한다.
/// </summary>
public partial class LobbyRoot : Node3D
{
    [Export] public double FallbackBpm = 30.0;

    private GameManager _gameManager = null!;
    private Conductor _conductor = null!;

    public override void _Ready()
    {
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.TransitionTo(GameFlowState.Lobby);

        _conductor = GetNode<Conductor>("/root/Conductor");
        _conductor.SetBpm(_gameManager.ComputeEffectiveBpm(FallbackBpm));
        _gameManager.EquippedWeaponChanged += OnLoadoutChanged;

        // Conductor는 씬이 바뀌어도 유지되므로, 이전 씬(전투)에서 붙인 MusicPlayer 참조를 비운다.
        _conductor.MusicPlayer = null;
        AddChild(new Metronome { Name = "Metronome" });

        _conductor.Play();
    }

    public override void _ExitTree()
    {
        _gameManager.EquippedWeaponChanged -= OnLoadoutChanged;
        _conductor.Stop();
    }

    private void OnLoadoutChanged(string weaponId)
    {
        _conductor.SetBpm(_gameManager.ComputeEffectiveBpm(FallbackBpm));
    }
}
