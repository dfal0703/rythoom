using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 전투 맵(battlemap1, battlemap2...)이 시작될 때 필요한 전투 세팅을 한 곳에 모아둔
/// 컴포넌트 — 각 배틀맵 씬의 루트 스크립트로 붙여 쓴다. GameFlowState를 Combat으로
/// 전환하고, 로비에서 고른 무기의 BPM으로 Conductor를 맞춰 곡을 재생 시작한다.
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
