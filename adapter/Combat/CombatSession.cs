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

	/// <summary>씬이 막 올라온 직후에는 첫 렌더(셰이더·메시 업로드)가 수 초 걸려 화면이 멈춘다. 그
	/// 동안 곡을 틀면 첫 화면이 뜰 때 이미 곡 앞부분이 지나가 있으므로, 프레임 간격이 이 값 미만인
	/// 프레임이 StableFramesBeforePlay번 이어진 뒤에 리듬과 곡을 시작한다.</summary>
	private const double HitchFrameSeconds = 0.05;
	private const int StableFramesBeforePlay = 3;
	/// <summary>프레임이 계속 느려도 이 프레임 수가 지나면 그냥 시작한다.</summary>
	private const int MaxFramesBeforePlay = 120;

	private Conductor? _conductor;
	private bool _playStarted;
	private int _framesWaited;
	private int _stableFrames;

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
	}

	public override void _Process(double delta)
	{
		if (_conductor is null || _playStarted)
			return;

		_framesWaited++;
		_stableFrames = delta < HitchFrameSeconds ? _stableFrames + 1 : 0;
		if (_stableFrames < StableFramesBeforePlay && _framesWaited < MaxFramesBeforePlay)
			return;

		_playStarted = true;
		_conductor.Play();
	}

	public override void _ExitTree()
	{
		_conductor?.Stop();
	}
}
