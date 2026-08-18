using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 전투 맵(battlemap1, 이후 battlemap2...)이 시작될 때 필요한 전투 세팅을 한 곳에
/// 모아둔 컴포넌트. 각 배틀맵 씬의 루트 스크립트로 붙여 쓴다 — 배틀맵이 늘어나도
/// 이 스크립트 하나만 재사용하면 되고, 전투 관련 셋업이 씬마다 흩어지지 않는다.
///
/// 지금 하는 일: GameFlowState를 Combat으로 전환하고, 로비에서 고른 무기의 BPM으로
/// Conductor를 맞춰서(무기마다 템포가 다름 — 2026-08-14 사용자 요청) 곡을 재생
/// 시작한다. 나중에 웨이브 스포너(Core.Waves.WaveScheduler) 등 다른 전투 시작
/// 로직이 생기면 여기에 같이 묶으면 됨.
/// </summary>
public partial class CombatSession : Node3D
{
	[Export] public NodePath MusicPlayerPath = "MusicPlayer";
	[Export] public double FallbackBpm = 30.0;

	private Conductor? _conductor;

	public override void _Ready()
	{
		var gameManager = GetNode<GameManager>("/root/GameManager");
		gameManager.TransitionTo(GameFlowState.Combat);
		gameManager.ResetBattleObjective();

		_conductor = GetNode<Conductor>("/root/Conductor");
		_conductor.SetBpm(gameManager.ComputeEffectiveBpm(FallbackBpm));

		if (HasNode(MusicPlayerPath) && GetNode(MusicPlayerPath) is AudioStreamPlayer musicPlayer && musicPlayer.Stream is not null)
			_conductor.MusicPlayer = musicPlayer;
		else
			GD.Print("[CombatSession] TODO: 배틀 음악 트랙 미할당 — 오디오 없이 리듬만 자체 진행됩니다.");

		_conductor.Play();
	}

	public override void _ExitTree()
	{
		_conductor?.Stop();
	}
}
