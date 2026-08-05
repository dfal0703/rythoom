using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 전투 맵(battlemap1, 이후 battlemap2...)이 시작될 때 필요한 전투 세팅을 한 곳에
/// 모아둔 컴포넌트. 각 배틀맵 씬의 루트 스크립트로 붙여 쓴다 — 배틀맵이 늘어나도
/// 이 스크립트 하나만 재사용하면 되고, 전투 관련 셋업이 씬마다 흩어지지 않는다.
///
/// 지금 하는 일: GameFlowState를 Combat으로 전환하고, 로비에서 고른 로드아웃으로
/// Conductor의 BPM을 계산해서(기획서: 원소 하나면 그 bpm, 둘이면 평균) 곡을 재생
/// 시작한다. 나중에 웨이브 스포너(Core.Waves.WaveScheduler) 등 다른 전투 시작
/// 로직이 생기면 여기에 같이 묶으면 됨.
/// </summary>
public partial class CombatSession : Node3D
{
    [Export] public NodePath MusicPlayerPath = "MusicPlayer";
    [Export] public double FallbackBpm = 60.0;

    private Conductor? _conductor;

    public override void _Ready()
    {
        var gameManager = GetNode<GameManager>("/root/GameManager");
        gameManager.TransitionTo(GameFlowState.Combat);

        _conductor = GetNode<Conductor>("/root/Conductor");
        _conductor.SetBpm(ComputeEffectiveBpm(gameManager));

        if (!HasNode(MusicPlayerPath) || GetNode(MusicPlayerPath) is not AudioStreamPlayer musicPlayer)
        {
            GD.PushWarning("[CombatSession] MusicPlayer 노드가 없어 리듬 타이밍이 비활성 상태입니다.");
            return;
        }

        _conductor.MusicPlayer = musicPlayer;
        if (musicPlayer.Stream is null)
        {
            GD.Print("[CombatSession] TODO: 배틀 음악 트랙 미할당 — BPM만 설정되고 Conductor는 대기 상태.");
            return;
        }

        _conductor.Play();
    }

    public override void _ExitTree()
    {
        _conductor?.Stop();
    }

    private double ComputeEffectiveBpm(GameManager gameManager)
    {
        bool hasLeft = gameManager.TryGetElement(gameManager.LeftElementId, out var left);
        bool hasRight = gameManager.TryGetElement(gameManager.RightElementId, out var right);

        if (hasLeft && hasRight)
            return ConductorCore.AverageBpm(left.Bpm, right.Bpm);
        if (hasLeft)
            return left.Bpm;
        if (hasRight)
            return right.Bpm;
        return FallbackBpm;
    }
}
