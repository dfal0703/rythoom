using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.Player;

/// <summary>1인칭 샷건 모델 — 카메라 자식으로 붙어 항상 화면에 보이는 저폴리
/// 프리미티브 조립체(player.tscn 참고). 장착 무기가 샷건일 때만 보이고, 그동안은
/// 자리표시자였던 HandOrbs 구체를 대신 숨긴다(레이저/저격/근접은 아직 모델이 없어
/// 기존 구체를 그대로 보여준다).
///
/// 위치/회전에 서로 다른 이벤트로 시작되는 애니메이션 세 개(발사 반동, 걷기 바빙,
/// 재장전)를 매 프레임 각자 계산해서 더한다 — 하나가 다른 하나를 덮어쓰지 않고
/// 항상 _restPosition/_restRotationDegrees 위에 합성된다.</summary>
public partial class ShotgunViewModel : Node3D
{
	private const string ShotgunWeaponId = "shotgun";

	[Export] public NodePath ModelPath = "Model";
	[Export] public NodePath HandsPath = "../Hands";
	/// <summary>Model 기준 상대 경로 — 더블배럴+탄창관 전체가 매달린 힌지
	/// (shotgun_model.tscn). 재장전 때 이걸 통째로 회전시켜 "총열을 꺾어 여는"
	/// 동작을 표현한다. 왼손(펌프 잡는 손)과 펌프 메시도 이 힌지의 자식이라
	/// 꺾일 때는 코드 없이 자동으로 같이 딸려 움직인다.</summary>
	[Export] public NodePath BarrelHingePath = "BarrelHinge";
	/// <summary>BarrelHinge 기준 상대 경로 — 펌프 액션 재현(UpdatePumpRack)에 쓴다.</summary>
	[Export] public NodePath PumpPath = "Pump";
	/// <summary>BarrelHinge 기준 상대 경로 — 왼손(펌프 잡는 손). 펌프 액션 단계에서
	/// 펌프와 정확히 같이 슬라이드시킨다(안 그러면 펌프만 손 안에서 미끄러지는
	/// 것처럼 보임).</summary>
	[Export] public NodePath LeftHandPath = "LeftHand";
	/// <summary>Model 기준 상대 경로 — 재장전 중 셸을 집어넣는 손(오른손, 방아쇠
	/// 손)을 직접 움직여서 "총알을 집어넣는" 동작을 표현한다.</summary>
	[Export] public NodePath RightHandPath = "RightHand";
	/// <summary>RightHand 기준 상대 경로 — 손에 들려있다 약실로 들어가는 셸 두 발
	/// (더블배럴이라 한 번에 2개, ShellLeft/ShellRight). 매번 새로 스폰하지 않고
	/// 이 쌍을 껐다 켜며 재사용한다.</summary>
	[Export] public NodePath ReloadShellPairPath = "ReloadShellPair";
	/// <summary>BarrelHinge 기준 상대 경로 — 우클릭 차지/산탄 난사 중 벌겋게
	/// 달아오르는 두 총열(UpdateBarrelHeat).</summary>
	[Export] public NodePath BarrelLeftPath = "BarrelLeft";
	[Export] public NodePath BarrelRightPath = "BarrelRight";
	/// <summary>BarrelHinge 기준 상대 경로 — 과열 재장전 중 연기가 피어오르는
	/// 지점(UpdateOverheatSmoke). 총열이 꺾여 열려 있는 동안에도 실제 총구
	/// 위치를 정확히 따라가도록 힌지 자식 노드를 그대로 쓴다.</summary>
	[Export] public NodePath MuzzlePointPath = "MuzzlePoint";
	/// <summary>Model 기준 상대 경로 — 총 몸체(리시버) 상단에서 튀어나온 두꺼운
	/// 사각 플레이트 3개(UpdateBoostPlates). 산탄 강화 단계(0~3)만큼 약실 쪽부터
	/// 순서대로 하나씩 켜진다.</summary>
	[Export] public NodePath BoostPlate1Path = "Receiver/BoostPlate1";
	[Export] public NodePath BoostPlate2Path = "Receiver/BoostPlate2";
	[Export] public NodePath BoostPlate3Path = "Receiver/BoostPlate3";

	/// <summary>발사 반동 킥(트라우마 0~1) 감쇠 속도 — FpsController.Shake와 별개로
	/// 존재하는 "총 모델 자체"의 반동(화면 반동이 아님). 회전만으로 반동을 표현하면
	/// 회전축(모델 원점, 리시버 근처)에 가까운 개머리판/그립은 거의 안 움직이고
	/// 총구만 크게 흔들리므로, 위치 킥(특히 Y)을 같이 줘서 총 전체가 평행이동으로
	/// 함께 반응하게 한다.</summary>
	[Export] public float RecoilDecayPerSecond = 13f;
	[Export] public float RecoilKickDistanceZ = 0.2f;
	[Export] public float RecoilKickDistanceY = 0.07f;
	[Export] public float RecoilKickDegrees = 16f;
	/// <summary>총구가 들리는 피치 반동만 trauma(amount, 0~2.5)의 거듭제곱으로
	/// 키운다 — 평소 한 발(amount=1)은 1의 거듭제곱이라 그대로 16도로 안 바뀌고,
	/// 우클릭 차지로 trauma가 커질수록(최대 2.5) 피치만 기하급수적으로 더 세게
	/// 튀어올라 "총구쪽 반동"이 확 두드러진다. Y/Z 평행이동 킥과 화면 흔들림은
	/// 그대로 선형이라 총 전체가 뒤로 빠지는 느낌은 안 바뀜.</summary>
	[Export] public float RecoilPitchChargeExponent = 2.2f;
	[Export] public float RecoilPitchMaxDegrees = 55f;

	/// <summary>걷는 동안 총이 발걸음에 맞춰 흔들리는 뷰 바빙 — 가로 X=sin(phase),
	/// 세로 Y=sin(phase*2)인 리사주 곡선이라 한 걸음마다 위아래로 두 번 튀는
	/// 궤적이 나온다. 위상은 이동 속도 비율만큼만 전진하므로 멈추면 정지하고
	/// 다시 걸어도 끊긴 위상에서 재개되지 않으며, 세기(BobIntensity)도 서서히
	/// 붙었다 빠져서 멈출 때 뚝 끊기지 않는다.</summary>
	[Export] public float BobCyclesPerSecond = 1.8f;
	[Export] public float BobHorizontalAmplitude = 0.012f;
	[Export] public float BobVerticalAmplitude = 0.018f;
	[Export] public float BobRollDegrees = 1.0f;
	[Export] public float BobSmoothingPerSecond = 8f;

	/// <summary>재장전 모션 — 브레이크액션(총열 꺾기)으로 새 셸을 삽탄한 뒤 펌프
	/// 액션까지 이어지는 4단계 + 과열일 때만 나타나는 톡톡 두드리는 단계(빈 탄피
	/// 배출은 재장전이 아니라 발사 순간 ShellCasingEjectEffect가 담당 —
	/// SkillCaster.TriggerFireEffects 참고). 진행률(progress,
	/// PlayerCombat.ShotgunReloadRemainingRatio 기반 — 과열로 늘어난 재장전도
	/// 자동으로 맞춰짐)의 경계 지점은 매 프레임 동적으로 계산된다(아래
	/// PumpRiseShare 등 참고):
	/// 1) [0, breakOpenEnd] 총열이 꺾여 열림.
	/// 2) [breakOpenEnd, insertEnd] 오른손이 약실로 뻗어 셸 두 발(더블배럴이라 한
	///    번에 2개)씩 밀어넣는다 — 이번에 채워야 할 사이클 수
	///    (PlayerCombat.ShotgunReloadCyclesTotal, 잔탄 부족분을 2로 올림 나눈
	///    값이라 홀수 잔탄은 무시하고 사이클 하나를 더 채움)만큼 반복한다.
	/// 3) [insertEnd, closeEnd] 총열이 닫힘.
	/// 4) [closeEnd, tapEnd] 과열일 때만 존재하는 구간(UpdateOverheatTap) — 총열은
	///    안 건드리고(구부러지지 않음) 오른손만 총구 쪽으로 뻗어 톡톡 두드린다.
	///    과열로 늘어난 시간의 절반을 이 구간이 반복 횟수로 흡수한다.
	/// 5) [tapEnd, 1] 펌프를 당겨 마무리하는 액션 — 항상 PumpRackCycles(1회)만
	///    반복하지만, 과열로 늘어난 시간의 나머지 절반만큼 이 구간의 "재생
	///    시간"이 늘어난다. 늘어난 시간은 "다 당긴 채 멈춰있는" 홀드 구간이
	///    아니라 당기고/미는 동작 자체의 재생 시간으로 들어가서 "뻑뻑해서
	///    천천히 당겨지는" 느낌을 낸다(UpdatePumpRack의 riseFraction/
	///    fallFraction 재분배).
	///
	/// 1)·2)·3)은 삽탄 사이클 수·과열 여부와 무관하게 항상 고정된 절대 시간을
	/// 차지한다 — 1)·3)은 PlayerCombat.ShotgunReloadBreakOpenSeconds/
	/// ShotgunReloadCloseSeconds, 2)는 사이클 수 ×
	/// PlayerCombat.ShotgunReloadInsertCycleSeconds. 과열로 늘어난 재장전 시간은
	/// 4)·5)로만 흡수되므로, 잔탄이 부족하거나 과열이어도 열기/삽탄/닫기 각
	/// 동작 자체의 재생 속도는 절대 바뀌지 않는다. 전체 틸트(숙임)/롤(총을
	/// 옆으로 눕혀 약실을 보여주는 각도, 총열이 열린 정도에 비례)도 과열 쪽이
	/// 더 크고, 좌우 흔들림도 추가된다.</summary>
	[Export] public float NormalReloadTiltDegrees = 10f;
	[Export] public float NormalReloadDropDistance = 0.03f;
	[Export] public float OverheatReloadTiltDegrees = 20f;
	[Export] public float OverheatReloadDropDistance = 0.05f;
	[Export] public float OverheatReloadShakeDegrees = 6f;
	[Export] public float OverheatShakeCycles = 3f;

	/// <summary>재장전 내내 총을 옆으로 눕혀(롤) 열린 약실이 카메라 쪽을 향하게
	/// 하는 각도 — 브레이크액션 샷건은 총열을 아래로 꺾는 것과 별개로 총 자체를
	/// 옆으로 눕혀야 약실 안이 보인다. 총열이 열린 정도(openFraction, 0~1)에
	/// 비례해서 걸렸다 풀린다 — 닫히면 롤도 같이 풀림.</summary>
	[Export] public float NormalReloadRollDegrees = 34f;
	[Export] public float OverheatReloadRollDegrees = 42f;

	/// <summary>총열 힌지가 완전히 열렸을 때 꺾이는 각도. 음수인 이유는 이 모델의
	/// 로컬 좌표계에서 -X 회전이 총구 방향을 아래로 꺾기 때문(총열이 아래로
	/// 처지며 열림).</summary>
	[Export] public float BreakOpenAngleDegrees = 38f;
	/// <summary>약실 목표 지점 — BarrelHinge 원점(피벗) 기준 로컬 Z 오프셋. 총열
	/// 메시(BarrelLeft/Right)는 힌지 기준 z=[-0.545, 0.005] 범위를 차지하므로,
	/// 이 값은 총열 뒤쪽 끝(z≈0)보다 살짝 더 리시버 쪽(양수)이어야 손/셸이
	/// 총열 튜브 안에 파묻히지 않는다. 이 오프셋을 매 프레임 힌지 각도만큼
	/// 직접 회전시켜 쓴다 — 그래야 총열이 얼마나 꺾여 열렸든(그리고 총이 롤로
	/// 얼마나 눕든, 이건 Model 전체가 같이 돌아서 자동으로 맞음) 손이 항상
	/// 실제 약실 위치를 향해 뻗는다.</summary>
	[Export] public float BreechReachOffsetZ = 0.03f;
	/// <summary>삽탄 사이클 한 번 안에서 손이 약실까지 뻗는/거두는 동작이 차지하는
	/// 몫(0~1, 나머지는 약실에 닿아 멈춰있는 홀드).</summary>
	[Export] public float InsertReachShare = 0.35f;
	[Export] public float InsertRetractShare = 0.3f;
	/// <summary>펌프 액션의 슬라이드 거리 — 평소/과열 모두 PumpRackCycles(1회)만
	/// 반복한다. 과열로 늘어난 시간의 절반은 아래 톡톡 두드리기 구간이, 나머지
	/// 절반은 이 펌프 구간의 "재생 시간"이 늘어나는 형태로 흡수한다(반복 횟수가
	/// 아니라 재생 시간). 다만 그 늘어난 시간을 그대로 "다 당긴 채 멈춰있는
	/// 시간"에 더하면 "당기고 오래 기다렸다 미는" 것처럼 보이므로, UpdateReload가
	/// 홀드 시간(PumpRiseShare/PumpFallShare 기준 baseline)은 거의 고정해두고
	/// 당기고/미는 동작 자체의 재생 시간만 늘려서 넘긴다.</summary>
	[Export] public float PumpRackSlideDistance = 0.09f;
	[Export] public int PumpRackCycles = 1;w
	/// <summary>펌프 한 사이클 안에서 뒤로 당기는 동작의 몫(0~1) — 나머지
	/// (1-이 값-PumpFallShare)는 "다 당긴 채 멈춰있는" 홀드 구간이다. 평소엔
	/// 이 비율 그대로 재생되지만, 과열로 펌프 구간 전체 시간이 늘어나면
	/// UpdateReload가 홀드의 절대 시간은 거의 고정해두고 당기기/밀기 몫만 키워서
	/// 다시 리스케일한 뒤 넘기므로, 과열이어도 "멈춰있는 시간"만 크게 늘지
	/// 않는다.</summary>
	[Export] public float PumpRiseShare = 0.28f;
	[Export] public float PumpFallShare = 0.08f;

	/// <summary>과열 재장전에서 늘어난 시간을 흡수하는 "톡톡 두드리기" 구간
	/// (UpdateOverheatTap) — 총이 약간 고장 나 있다가 스스로 회복하려는
	/// 것처럼, 오른손이 총구 쪽으로 한 번 뻗어 그 자리에 머문 채 작게 톡톡
	/// 두드리는 동작을 닫기가 끝난 뒤 반복한다(펌프 액션 전). 큰 이동(뻗기/
	/// 거두기)은 이 구간 전체에서 딱 한 번만 하고, 그 사이에 작은 두드림
	/// (OverheatTapKnockDistance)만 반복해서 손이 휴식 자세까지 왕복하지
	/// 않는다. 총열 힌지는 전혀 건드리지 않는다.
	///
	/// 두드림 횟수는 시간 예산에서 역산하지 않고 항상 OverheatTapKnockCount로
	/// 고정한다 — 이 구간이 차지하는 시간 자체를
	/// OverheatTapCycleSeconds*OverheatTapKnockCount로 고정해두고, 과열로
	/// 늘어난 시간 중 이 구간이 다 못 쓴 나머지는 전부 펌프 재생 시간으로
	/// 넘긴다.</summary>
	[Export] public float OverheatTapCycleSeconds = 0.6f;
	[Export] public int OverheatTapKnockCount = 2;
	[Export] public float OverheatTapForwardDistance = 0.45f;
	[Export] public float OverheatTapUpDistance = 0.2f;
	[Export] public float OverheatTapKnockDistance = 0.04f;

	/// <summary>과열 재장전(IsShotgunOverheated) 동안 총구에서 이 간격(초)마다
	/// OverheatSmokeEffect를 하나씩 스폰한다(UpdateOverheatSmoke) — 재장전이
	/// 끝나거나 과열이 아니면 즉시 멈춘다.</summary>
	[Export] public float OverheatSmokeIntervalSeconds = 0.16f;

	/// <summary>우클릭 차지 시간에 비례해 총열이 벌겋게 달아오르는 이펙트(0=평소
	/// 검은 총열~1=최대로 달아오름) — 산탄 난사 스킬이 활성 상태인 동안도 항상
	/// 최대치로 고정된다. ChargeHeatFullSeconds는 차지 몇 초 만에 최대로
	/// 달아오르는지(PlayerCombat.ChargeHeldSeconds 기준, 실제 초 단위 — 데미지
	/// 스케일이 쓰는 박자 기준과는 별개의 순수 시각 연출용 상수). 총열 셰이더
	/// (barrel_heat.gdshader)가 총구 쪽(MuzzleBias~1)이 약실 쪽(MuzzleBias)보다
	/// 더 뜨겁게 보이는 세로 그라데이션을 만들고, C#은 heat_ratio 하나만 매겨준다.</summary>
	[Export] public float ChargeHeatFullSeconds = 1.6f;
	[Export] public float HeatChangeSpeed = 4f;
	[Export] public Color HeatColdColor = new(0.07f, 0.07f, 0.08f);
	[Export] public Color HeatHotColor = new(0.95f, 0.15f, 0.03f);
	[Export] public float HeatMuzzleBias = 0.05f;
	/// <summary>t(0=약실~1=총구)를 거듭제곱으로 눌러서 총구 쪽으로 갈수록 계속
	/// 진해지기만 하는 연속 곡선 — 평평한 구간이 없어 색이 어디서도 뚝 끊기지
	/// 않는다.</summary>
	[Export] public float HeatGradientPower = 2.4f;
	[Export] public float HeatMaxEmissionEnergy = 2.5f;

	/// <summary>산탄 강화(shotgun_boost) 단계(0~3)만큼 리시버 플레이트가 약실→총구
	/// 순서로 하나씩 빨갛게 켜지는 인디케이터. LerpSpeed는 On/Off가 아주
	/// 짧게(약 0.1초) 스냅되는 정도. 켜진 뒤엔 사인파로 밝기가 약하게 웅웅거리며
	/// 오르내린다(HumSpeed/HumAmount) — 켜진 플레이트 전부 같은 위상으로 동시에
	/// 웅웅거린다. 이 프로젝트엔 Glow가 없어 emission만으론 안 보이므로
	/// (barrel_heat와 같은 이유) 알베도 자체의 혼합 비율을 흔들어야 실제로 밝기
	/// 변화가 눈에 보인다.</summary>
	[Export] public Color BoostPlateLitColor = new(1f, 0.1f, 0.08f);
	[Export] public float BoostPlateLerpSpeed = 10f;
	[Export] public float BoostPlateMaxEmissionEnergy = 3.5f;
	[Export] public float BoostPlateHumSpeed = 6f;
	[Export] public float BoostPlateHumAmount = 0.95f;

	private Node3D _model = null!;
	private Node3D _hands = null!;
	private Node3D _barrelHinge = null!;
	private Node3D _pump = null!;
	private Node3D _leftHand = null!;
	private Node3D _rightHand = null!;
	private Node3D _reloadShellPair = null!;
	private MeshInstance3D _barrelLeft = null!;
	private MeshInstance3D _barrelRight = null!;
	private Node3D _muzzlePoint = null!;
	private readonly StandardMaterial3D[] _boostPlateMaterials = new StandardMaterial3D[3];
	private readonly float[] _boostPlateLitRatio = new float[3];
	private Color _boostPlateColdColor;
	private GameManager _gameManager = null!;
	private FpsController _controller = null!;
	private PlayerCombat _combat = null!;

	private Vector3 _restPosition;
	private Vector3 _restRotationDegrees;
	private Vector3 _barrelHingeRestRotationDegrees;
	private Vector3 _pumpRestPosition;
	private Vector3 _leftHandRestPosition;
	private Vector3 _rightHandRestPosition;
	private ShaderMaterial _barrelHeatMaterial = null!;
	private float _barrelHeatRatio;
	private float _recoilTrauma;
	private float _bobPhase;
	private float _bobIntensity;
	private float _smokeSpawnTimer;

	public override void _Ready()
	{
		_model = GetNode<Node3D>(ModelPath);
		_hands = GetNode<Node3D>(HandsPath);
		_barrelHinge = _model.GetNode<Node3D>(BarrelHingePath);
		_pump = _barrelHinge.GetNode<Node3D>(PumpPath);
		_leftHand = _barrelHinge.GetNode<Node3D>(LeftHandPath);
		_rightHand = _model.GetNode<Node3D>(RightHandPath);
		_reloadShellPair = _rightHand.GetNode<Node3D>(ReloadShellPairPath);
		_barrelLeft = _barrelHinge.GetNode<MeshInstance3D>(BarrelLeftPath);
		_barrelRight = _barrelHinge.GetNode<MeshInstance3D>(BarrelRightPath);
		_muzzlePoint = _barrelHinge.GetNode<Node3D>(MuzzlePointPath);
		_restPosition = _model.Position;
		_restRotationDegrees = _model.RotationDegrees;
		_barrelHingeRestRotationDegrees = _barrelHinge.RotationDegrees;
		_pumpRestPosition = _pump.Position;
		_leftHandRestPosition = _leftHand.Position;
		_rightHandRestPosition = _rightHand.Position;

		SetupBarrelHeatMaterial();
		SetupBoostPlate(0, BoostPlate1Path);
		SetupBoostPlate(1, BoostPlate2Path);
		SetupBoostPlate(2, BoostPlate3Path);

		_gameManager = GetNode<GameManager>("/root/GameManager");
		_gameManager.EquippedWeaponChanged += OnWeaponChanged;
		OnWeaponChanged(_gameManager.EquippedWeaponId);

		_controller = GetNode<FpsController>("../..");
		_controller.WeaponFired += OnWeaponFired;

		_combat = GetNode<PlayerCombat>("%Combat");
	}

	/// <summary>총열 두 개에 전용 발열 그라데이션 셰이더(barrel_heat.gdshader)를
	/// 입힌다 — 리시버/트리거가드/탄창관 등 다른 부품 머티리얼은 안 건드림.</summary>
	private void SetupBarrelHeatMaterial()
	{
		_barrelHeatMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/barrel_heat.gdshader") };
		_barrelHeatMaterial.SetShaderParameter("albedo_cold", HeatColdColor);
		_barrelHeatMaterial.SetShaderParameter("albedo_hot", HeatHotColor);
		_barrelHeatMaterial.SetShaderParameter("muzzle_bias", HeatMuzzleBias);
		_barrelHeatMaterial.SetShaderParameter("gradient_power", HeatGradientPower);
		_barrelHeatMaterial.SetShaderParameter("emission_max", HeatMaxEmissionEnergy);
		_barrelLeft.SetSurfaceOverrideMaterial(0, _barrelHeatMaterial);
		_barrelRight.SetSurfaceOverrideMaterial(0, _barrelHeatMaterial);
	}

	/// <summary>리시버와 공유하던 머티리얼을 그대로 건드리면 로비 제단에 전시된
	/// shotgun_model.tscn 사본까지 같이 빛나 버리므로, 플레이트마다 복제해서
	/// 독립적으로 켜고 끈다.</summary>
	private void SetupBoostPlate(int index, NodePath path)
	{
		var plate = _model.GetNode<MeshInstance3D>(path);
		var material = (StandardMaterial3D)plate.GetSurfaceOverrideMaterial(0)!.Duplicate();
		if (index == 0)
			_boostPlateColdColor = material.AlbedoColor;
		plate.SetSurfaceOverrideMaterial(0, material);
		_boostPlateMaterials[index] = material;
	}

	public override void _ExitTree()
	{
		_gameManager.EquippedWeaponChanged -= OnWeaponChanged;
		_controller.WeaponFired -= OnWeaponFired;
	}

	private void OnWeaponChanged(string? weaponId)
	{
		bool isShotgun = weaponId == ShotgunWeaponId;
		Visible = isShotgun;
		_hands.Visible = !isShotgun;
	}

	private void OnWeaponFired(float recoilStrength)
	{
		_recoilTrauma = Mathf.Min(2.5f, _recoilTrauma + recoilStrength);
	}

	public override void _Process(double delta)
	{
		float dt = (float)delta;
		Vector3 recoilOffset = UpdateRecoil(dt, out float recoilPitchDegrees);
		Vector3 bobOffset = UpdateWalkBob(dt, out float bobRollDegrees);
		Vector3 reloadOffset = UpdateReload(out float reloadPitchDegrees, out float reloadRollDegrees, out float hingeAngleDegrees);

		_model.Position = _restPosition + recoilOffset + bobOffset + reloadOffset;
		Vector3 rot = _restRotationDegrees;
		rot.X += reloadPitchDegrees - recoilPitchDegrees;
		rot.Z += bobRollDegrees + reloadRollDegrees;
		_model.RotationDegrees = rot;

		Vector3 hingeRot = _barrelHingeRestRotationDegrees;
		hingeRot.X += hingeAngleDegrees;
		_barrelHinge.RotationDegrees = hingeRot;

		UpdateBarrelHeat(dt);
		UpdateBoostPlates(dt);
		UpdateOverheatSmoke(dt);
	}

	/// <summary>총열 셰이더의 heat_ratio를 갱신 — 목표치는 산탄 난사가 활성이면
	/// 항상 최대(1), 아니면 우클릭 차지 경과 시간(PlayerCombat.ChargeHeldSeconds)을
	/// ChargeHeatFullSeconds로 나눈 비율. 그라데이션 자체(총구가 약실보다 더
	/// 뜨거움)는 셰이더의 정점 위치 기반 v_gradient가 담당하고, 여기선 전체
	/// 진행도 하나만 넘긴다.</summary>
	private void UpdateBarrelHeat(float delta)
	{
		float targetHeat = _combat.IsShotgunSprayActive
			? 1f
			: Mathf.Clamp((float)(_combat.ChargeHeldSeconds / ChargeHeatFullSeconds), 0f, 1f);
		_barrelHeatRatio = Mathf.MoveToward(_barrelHeatRatio, targetHeat, HeatChangeSpeed * delta);
		_barrelHeatMaterial.SetShaderParameter("heat_ratio", _barrelHeatRatio);
	}

	/// <summary>산탄 강화 단계(0~3)만큼 리시버 플레이트를 약실 쪽(인덱스 0)부터
	/// 순서대로 켠다 — 티어가 i보다 크면 그 플레이트는 목표 1(켜짐), 아니면
	/// 0(꺼짐)으로 짧게 스냅(MoveToward)한다. 켜진 뒤엔 모든 플레이트가 같은
	/// 위상의 사인파로 밝기를 약하게 흔들어 다같이 "웅웅거리는" 느낌을 준다.</summary>
	private void UpdateBoostPlates(float delta)
	{
		int tier = _combat.ShotgunBoostTier;
		double now = Time.GetTicksMsec() / 1000.0;
		// ratio(0~1)에 그냥 사인값을 더하면 ratio=1일 때 위쪽 절반이 클램프에
		// 잘려서 거의 안 보였다 — (1-HumAmount)~1 사이를 통째로 오가게 해서
		// 파동 전체가 다 보이게 한다. 위상을 플레이트마다 다르게 주지 않아
		// 켜진 플레이트 전부 동시에 밝아졌다 어두워진다.
		float wave = Mathf.Sin((float)(now * BoostPlateHumSpeed)) * 0.5f + 0.5f;
		for (int i = 0; i < _boostPlateMaterials.Length; i++)
		{
			float target = i < tier ? 1f : 0f;
			_boostPlateLitRatio[i] = Mathf.MoveToward(_boostPlateLitRatio[i], target, BoostPlateLerpSpeed * delta);
			var material = _boostPlateMaterials[i];
			float ratio = _boostPlateLitRatio[i];
			float glow = ratio > 0.01f ? Mathf.Lerp(1f - BoostPlateHumAmount, 1f, wave) * ratio : 0f;
			material.AlbedoColor = _boostPlateColdColor.Lerp(BoostPlateLitColor, glow);
			material.EmissionEnabled = ratio > 0.01f;
			material.Emission = BoostPlateLitColor;
			material.EmissionEnergyMultiplier = glow * BoostPlateMaxEmissionEnergy;
		}
	}

	/// <summary>과열 재장전 동안 총구에서 OverheatSmokeIntervalSeconds마다 연기
	/// 한 뭉치(OverheatSmokeEffect)를 스폰한다 — 과열이 아니면 타이머를 0으로
	/// 묶어둬서 다시 과열이 시작되는 즉시(대기 없이) 첫 뭉치가 나가게 한다.</summary>
	private void UpdateOverheatSmoke(float delta)
	{
		if (!_combat.IsShotgunOverheated)
		{
			_smokeSpawnTimer = 0f;
			return;
		}

		_smokeSpawnTimer -= delta;
		if (_smokeSpawnTimer > 0f)
			return;

		_smokeSpawnTimer = OverheatSmokeIntervalSeconds;
		OverheatSmokeEffectSpawner.Spawn(_muzzlePoint);
	}

	private Vector3 UpdateRecoil(float delta, out float pitchDegrees)
	{
		_recoilTrauma = Mathf.Max(0f, _recoilTrauma - RecoilDecayPerSecond * delta);
		float amount = _recoilTrauma;
		pitchDegrees = Mathf.Min(RecoilPitchMaxDegrees, RecoilKickDegrees * Mathf.Pow(amount, RecoilPitchChargeExponent));
		return new Vector3(0f, RecoilKickDistanceY * amount, RecoilKickDistanceZ * amount);
	}

	/// <summary>재장전 중이 아니면 전부 0(무반응)이고 손/셸/힌지/펌프도 휴식 자세로
	/// 되돌린다. 재장전 중이면 진행률(progress, 0=시작~1=끝)을 실제 남은 시간
	/// 비율에서 뽑아 쓰므로 과열로 2배 늘어난 재장전이어도 애니메이션이 그
	/// 늘어난 시간에 맞춰 저절로 늘어난다. envelope는 시작/끝에서 0으로 수렴하는
	/// 사인 곡선이라 재장전 전후의 정지 자세와 이 애니메이션이 튀지 않고
	/// 이어진다.</summary>
	private Vector3 UpdateReload(out float pitchDegrees, out float rollDegrees, out float hingeAngleDegrees)
	{
		if (!_combat.IsShotgunReloading)
		{
			pitchDegrees = 0f;
			rollDegrees = 0f;
			hingeAngleDegrees = 0f;
			_rightHand.Position = _rightHandRestPosition;
			_reloadShellPair.Visible = false;
			_reloadShellPair.Basis = Basis.Identity;
			_pump.Position = _pumpRestPosition;
			_leftHand.Position = _leftHandRestPosition;
			return Vector3.Zero;
		}

		float progress = 1f - (float)_combat.ShotgunReloadRemainingRatio;
		// 숙이는 동작 자체는 아주 짧게 스냅하고, 그 자세를 재장전 내내 딱 고정해서
		// 유지하다가, 끝날 때 다시 스냅해서 원위치로 — 기계적으로 딱딱 끊어지는 느낌.
		float envelope = SnapEnvelope01(progress, 0.07f, 0.07f);
		bool overheated = _combat.IsShotgunOverheated;

		// 열기/삽탄/닫기는 항상 절대 시간(초) 그대로 고정 — 과열로 늘어난 시간은
		// 절반씩 톡톡 두드리기 구간(반복 횟수↑)과 펌프 구간(재생 시간↑)이 나눠
		// 흡수한다. actualTotalSeconds는 이번 재장전이 실제로 걸리는 총 시간
		// (과열이면 이미 배율이 반영된 값)이라, 이 값을 progress(0~1)의 실제
		// 시간 축으로 삼는다.
		int cyclesTotal = _combat.ShotgunReloadCyclesTotal;
		double insertSeconds = cyclesTotal * _combat.ShotgunReloadInsertCycleSeconds;
		double actualTotalSeconds = System.Math.Max(0.0001, _combat.ShotgunReloadTotalSeconds);

		double openSeconds = _combat.ShotgunReloadBreakOpenSeconds;
		double closeSeconds = _combat.ShotgunReloadCloseSeconds;
		double pumpBaselineSeconds = _combat.ShotgunReloadPumpBaselineSeconds;

		// 과열이 아니면 0에 가까워 tapEnd==closeEnd가 되어 5)의 폭이 그대로 0.
		double extraSeconds = System.Math.Max(0.0,
			actualTotalSeconds - openSeconds - insertSeconds - closeSeconds - pumpBaselineSeconds);
		// 두드림 횟수는 항상 OverheatTapKnockCount로 고정 — 시간 예산에서
		// 역산하지 않는다. 이 구간이 다 못 쓴 나머지 extraSeconds는 전부 아래
		// 펌프 재생 시간으로 넘어간다.
		double tapPhaseSeconds = OverheatTapCycleSeconds * OverheatTapKnockCount;
		double tapSeconds = System.Math.Min(extraSeconds, tapPhaseSeconds);
		int tapCycles = tapSeconds > tapPhaseSeconds * 0.5 ? OverheatTapKnockCount : 0;
		if (tapCycles == 0)
			tapSeconds = 0.0;

		float breakOpenEnd = (float)(openSeconds / actualTotalSeconds);
		float insertEnd = breakOpenEnd + (float)(insertSeconds / actualTotalSeconds);
		float closeEnd = insertEnd + (float)(closeSeconds / actualTotalSeconds);
		float tapEnd = closeEnd + (float)(tapSeconds / actualTotalSeconds);

		hingeAngleDegrees = ComputeHingeAngleDegrees(progress, breakOpenEnd, insertEnd, closeEnd);
		float openFraction = -hingeAngleDegrees / BreakOpenAngleDegrees;

		float loadProgress = Mathf.Clamp(
			Mathf.InverseLerp(breakOpenEnd, insertEnd, progress), 0f, 0.999f);
		UpdateShellInsert(loadProgress, cyclesTotal, hingeAngleDegrees);

		if (tapCycles > 0 && progress >= closeEnd && progress < tapEnd)
		{
			float tapPhaseProgress = Mathf.Clamp(
				Mathf.InverseLerp(closeEnd, tapEnd, progress), 0f, 0.999f);
			UpdateOverheatTap(tapPhaseProgress, tapCycles);
		}

		// [tapEnd, 1] 구간 전체가 펌프 몫 — 실제 걸리는 시간은
		// actualTotalSeconds*(1-tapEnd) = pumpBaselineSeconds + (extraSeconds-tapSeconds)
		// 이라 과열이면 baseline보다 길어진다. 그 늘어난 만큼을 그대로 "멈춰있는
		// 시간"에 더하면 어색하므로, 멈춰있는 시간(홀드)의 절대 길이는 baseline
		// 기준으로 거의 고정해두고 당기기/밀기 몫만 재분배해서 넘긴다.
		double pumpSeconds = System.Math.Max(0.01, actualTotalSeconds * (1.0 - tapEnd));
		double pumpHoldSeconds = pumpBaselineSeconds * (1.0 - PumpRiseShare - PumpFallShare);
		double pumpMotionSeconds = System.Math.Max(0.02, pumpSeconds - pumpHoldSeconds);
		double pumpRiseSeconds = pumpMotionSeconds * (PumpRiseShare / (PumpRiseShare + PumpFallShare));
		float pumpRiseFraction = (float)(pumpRiseSeconds / pumpSeconds);
		float pumpFallFraction = (float)((pumpMotionSeconds - pumpRiseSeconds) / pumpSeconds);

		float pumpProgress = Mathf.Clamp(Mathf.InverseLerp(tapEnd, 1f, progress), 0f, 0.999f);
		UpdatePumpRack(pumpProgress, PumpRackCycles, pumpRiseFraction, pumpFallFraction);

		if (overheated)
		{
			pitchDegrees = OverheatReloadTiltDegrees * envelope;
			float shake = Mathf.Sin(progress * OverheatShakeCycles * Mathf.Tau) * OverheatReloadShakeDegrees;
			rollDegrees = OverheatReloadRollDegrees * openFraction + shake * envelope;
			return new Vector3(0f, -OverheatReloadDropDistance * envelope, 0f);
		}

		pitchDegrees = NormalReloadTiltDegrees * envelope;
		rollDegrees = NormalReloadRollDegrees * openFraction;
		return new Vector3(0f, -NormalReloadDropDistance * envelope, 0f);
	}

	/// <summary>진행률 기준 총열 힌지 각도 — 여는 구간(0~breakOpenEnd)에서
	/// 0→-BreakOpenAngleDegrees, 배출/삽탄 구간(~insertEnd)엔 열린 채 유지, 닫는
	/// 구간(~closeEnd)에서 다시 0으로, 그 이후(펌프 액션 단계)는 계속 닫힌 채(0)
	/// 유지. 여는 쪽은 SnapOut01(홱 튕겨 열리듯 빠르게 시작해 서서히 멈춤), 닫는
	/// 쪽은 SnapIn01(버티다가 마지막에 탁 닫힘)로 비대칭 스냅을 줘서 부드러운
	/// SmoothStep보다 훨씬 기계적으로 보이게 한다.</summary>
	private float ComputeHingeAngleDegrees(float progress, float breakOpenEnd, float insertEnd, float closeEnd)
	{
		if (progress < breakOpenEnd)
			return -BreakOpenAngleDegrees * SnapOut01(progress / breakOpenEnd);
		if (progress < insertEnd)
			return -BreakOpenAngleDegrees;
		if (progress < closeEnd)
			return -BreakOpenAngleDegrees * (1f - SnapIn01((progress - insertEnd) / (closeEnd - insertEnd)));
		return 0f;
	}

	/// <summary>셸 두 발씩 밀어넣는 주기를 cyclesTotal번 반복 — loadProgress는 삽탄
	/// 구간 안에서만 0~1로 흐르는 하위 진행률. 목표 지점은 hingeAngleDegrees로 매번
	/// 다시 계산해(ComputeBreechTarget) 총열이 어느 각도든 손이 실제 약실을
	/// 향한다.</summary>
	private void UpdateShellInsert(float loadProgress, int cyclesTotal, float hingeAngleDegrees)
	{
		float cycleProgress = loadProgress * cyclesTotal;
		float cyclePhase = cycleProgress - Mathf.Floor(cycleProgress);
		float reach = SnapEnvelope01(cyclePhase, InsertReachShare, InsertRetractShare);
		Vector3 breechTarget = ComputeBreechTarget(hingeAngleDegrees);
		_rightHand.Position = _rightHandRestPosition.Lerp(breechTarget, reach);

		float holdShare = 1f - InsertReachShare - InsertRetractShare;
		float visibleStart = InsertReachShare * 0.65f;
		float visibleEnd = InsertReachShare + holdShare * 0.65f;
		_reloadShellPair.Visible = cyclePhase > visibleStart && cyclePhase < visibleEnd;
		ApplyReloadShellTilt(hingeAngleDegrees);
	}

	/// <summary>과열 재장전에서 늘어난 시간의 절반을 흡수하는 "톡톡 두드리기"
	/// 동작 — 큰 이동(총구 쪽으로 뻗기/거두기)은 tapPhaseProgress 기준으로 이
	/// 구간 전체에서 딱 한 번만 일어나고(reach), 그 뻗은 채로 머무는 동안
	/// cycles번의 작은 두드림(knock, OverheatTapKnockDistance만큼 아래로 톡톡)이
	/// 반복된다. 총열 힌지는 전혀 건드리지 않는다.</summary>
	private void UpdateOverheatTap(float tapPhaseProgress, int cycles)
	{
		float reach = SnapEnvelope01(tapPhaseProgress, 0.15f, 0.15f);
		Vector3 reachTarget = _rightHandRestPosition + new Vector3(0f, OverheatTapUpDistance, -OverheatTapForwardDistance);
		Vector3 basePosition = _rightHandRestPosition.Lerp(reachTarget, reach);

		// 사인 기반 곡선(0~2π×cycles를 매끄럽게 오르내림)에 지수(KnockSharpness)를
		// 씌워서, 사이클 경계 없는 연속 함수를 유지한 채로 대부분 쉬다가(0 근처)
		// 순간적으로 확 튀어오르는 스냅감을 낸다. reach로 한 번 더 스케일해서
		// 손이 다 뻗기/거두기 전(reach가 아직 작을 때)에는 두드림도 약하게
		// 시작/끝난다.
		const float KnockSharpness = 3f;
		float raw = (1f - Mathf.Cos(tapPhaseProgress * Mathf.Tau * cycles)) * 0.5f;
		float knock = Mathf.Pow(raw, KnockSharpness) * reach;
		Vector3 knockOffset = new(0f, -OverheatTapKnockDistance * knock, 0f);

		_rightHand.Position = basePosition + knockOffset;
	}

	/// <summary>ReloadShellPair(들려있는 셸)를 총열이 꺾인 각도만큼 같이 기울인다 —
	/// RightHand가 고정된 90도 회전을 갖고 있어서 힌지 회전을 그대로 셸에 옮기면
	/// 축이 안 맞으므로, RightHand 기준(로컬)으로 변환한 회전을 얹는다:
	/// R_local = RightHand⁻¹ · Rx(hinge) · RightHand. 이 컨젤게이션 덕분에
	/// RightHand가 어떤 고정 회전을 갖든(축 대응을 손으로 계산할 필요 없이) 셸이
	/// 정확히 총열과 같은 양만큼 기운다.</summary>
	private void ApplyReloadShellTilt(float hingeAngleDegrees)
	{
		Basis hingeRotation = new Basis(Vector3.Right, Mathf.DegToRad(hingeAngleDegrees));
		Basis rightHandBasis = _rightHand.Basis;
		_reloadShellPair.Basis = rightHandBasis.Inverse() * hingeRotation * rightHandBasis;
	}

	/// <summary>약실 목표 지점을 Model 로컬 좌표로 계산 — BarrelHinge 원점(Model
	/// 기준 고정 위치)에서 로컬 -Z로 BreechReachOffsetZ만큼 들어간 점을, 힌지가
	/// 지금 열린 각도(hingeAngleDegrees, X축 회전)만큼 같이 회전시킨다. 이러면
	/// 총열을 안 연 상태(0도)든 완전히 연 상태든 그 사이 어느 각도든, 그리고
	/// (Model 자체가 롤로 얼마나 눕든 — 이건 Model 전체가 같이 회전해서 자동으로
	/// 맞음) 항상 실제 약실이 있는 지점을 정확히 가리킨다.</summary>
	private Vector3 ComputeBreechTarget(float hingeAngleDegrees)
	{
		float rad = Mathf.DegToRad(hingeAngleDegrees);
		float y = -BreechReachOffsetZ * Mathf.Sin(rad);
		float z = BreechReachOffsetZ * Mathf.Cos(rad);
		return _barrelHinge.Position + new Vector3(0f, y, z);
	}

	/// <summary>펌프(및 그걸 쥔 왼손)를 cycles번(항상 PumpRackCycles=1) 앞뒤로
	/// 슬라이드 — riseFraction/fallFraction은 UpdateReload가 매 프레임 다시
	/// 계산해서 넘겨준다: 평소엔 PumpRiseShare/PumpFallShare 그대로지만, 과열로
	/// 이 구간 전체 재생 시간이 늘어나면 "다 당긴 채 멈춰있는" 홀드 시간은 거의
	/// 고정한 채 당기기/밀기 몫만 커지도록 재분배된 값이 들어온다 — 그래야
	/// 과열이어도 "당기고 오래 멈췄다 미는" 게 아니라 "당기고 미는 동작 자체가
	/// 느려지는" 것처럼 보인다.</summary>
	private void UpdatePumpRack(float pumpProgress, int cycles, float riseFraction, float fallFraction)
	{
		float cycleProgress = pumpProgress * cycles;
		float cyclePhase = cycleProgress - Mathf.Floor(cycleProgress);
		// 뒤로 당길 땐 힘주는 느낌으로 좀 더 걸리고, 앞으로 놓을 땐 탁 튕기듯
		// 아주 빠르게 — 실제 펌프 액션의 "철컥" 느낌에 가깝다.
		float slide = SnapEnvelope01(cyclePhase, riseFraction, fallFraction);
		Vector3 offset = new(0f, 0f, slide * PumpRackSlideDistance);
		_pump.Position = _pumpRestPosition + offset;
		_leftHand.Position = _leftHandRestPosition + offset;
	}

	/// <summary>0→1→0 "스냅" 곡선 — 순수 Sin(t*Pi)와 달리 가운데(riseFraction~
	/// 1-fallFraction)는 1로 딱 고정되는 구간(hold)이 있고, 앞뒤로만 빠르게
	/// 스냅한다. 계속 부드럽게 움직이는 사인 곡선과 달리 "확 움직였다 딱 멈추는"
	/// 기계적인 느낌을 낸다.</summary>
	private static float SnapEnvelope01(float t, float riseFraction, float fallFraction)
	{
		t = Mathf.Clamp(t, 0f, 1f);
		if (t < riseFraction)
			return SnapOut01(t / riseFraction);
		float fallStart = 1f - fallFraction;
		if (t > fallStart)
			return 1f - SnapIn01((t - fallStart) / fallFraction);
		return 1f;
	}

	/// <summary>빠르게 튕겨나가듯 시작해 서서히 멈추는 이즈아웃(5제곱) — 일반
	/// SmoothStep보다 초반 가속이 훨씬 급격해서 "홱" 움직이는 느낌이 강하다.</summary>
	private static float SnapOut01(float t)
	{
		t = Mathf.Clamp(t, 0f, 1f);
		float inv = 1f - t;
		return 1f - inv * inv * inv * inv * inv;
	}

	/// <summary>버티고 있다가 막판에 탁 움직이는 이즈인(6제곱) — SnapOut01의 반대
	/// 성질: 대부분 거의 안 움직이다가 끝에서 갑자기 확 붙는다.</summary>
	private static float SnapIn01(float t)
	{
		t = Mathf.Clamp(t, 0f, 1f);
		float t3 = t * t * t;
		return t3 * t3;
	}

	private Vector3 UpdateWalkBob(float delta, out float rollDegrees)
	{
		Vector2 horizontalVelocity = new(_controller.Velocity.X, _controller.Velocity.Z);
		float speedRatio = Mathf.Clamp(horizontalVelocity.Length() / _controller.MoveSpeed, 0f, 1f);

		_bobIntensity = Mathf.MoveToward(_bobIntensity, speedRatio, BobSmoothingPerSecond * delta);
		_bobPhase += delta * BobCyclesPerSecond * Mathf.Tau * speedRatio;

		float sway = Mathf.Sin(_bobPhase) * _bobIntensity;
		float bounce = Mathf.Sin(_bobPhase * 2f) * _bobIntensity;
		rollDegrees = sway * BobRollDegrees;
		return new Vector3(sway * BobHorizontalAmplitude, bounce * BobVerticalAmplitude, 0f);
	}
}
