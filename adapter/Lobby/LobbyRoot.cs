using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 로비에서도 리듬 UI(RhythmRing)가 돌아가도록 Conductor를 켜둔다. 전투처럼 판정에
/// 쓰이진 않지만, 제단에서 원소를 고를 때마다 실효 BPM(GameManager.ComputeEffectiveBpm)이
/// 바뀌는 걸 링 속도로 미리 보여줘서 "이 조합이면 이런 템포"를 감으로 느끼게 해준다.
/// </summary>
public partial class LobbyRoot : Node3D
{
    [Export] public NodePath MusicPlayerPath = "MusicPlayer";
    [Export] public double FallbackBpm = 60.0;

    private GameManager _gameManager = null!;
    private Conductor _conductor = null!;

    public override void _Ready()
    {
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.TransitionTo(GameFlowState.Lobby);

        _conductor = GetNode<Conductor>("/root/Conductor");
        _conductor.SetBpm(_gameManager.ComputeEffectiveBpm(FallbackBpm));
        _gameManager.LeftElementChanged += OnLoadoutChanged;
        _gameManager.RightElementChanged += OnLoadoutChanged;

        if (!HasNode(MusicPlayerPath) || GetNode(MusicPlayerPath) is not AudioStreamPlayer musicPlayer)
        {
            GD.PushWarning("[LobbyRoot] MusicPlayer 노드가 없어 리듬 타이밍이 비활성 상태입니다.");
            return;
        }

        _conductor.MusicPlayer = musicPlayer;
        if (musicPlayer.Stream is null)
        {
            GD.Print("[LobbyRoot] TODO: 로비 음악 트랙 미할당 — BPM만 설정되고 Conductor는 대기 상태.");
            return;
        }

        _conductor.Play();
    }

    public override void _ExitTree()
    {
        _gameManager.LeftElementChanged -= OnLoadoutChanged;
        _gameManager.RightElementChanged -= OnLoadoutChanged;
        _conductor.Stop();
    }

    private void OnLoadoutChanged(string elementId)
    {
        _conductor.SetBpm(_gameManager.ComputeEffectiveBpm(FallbackBpm));
    }
}
