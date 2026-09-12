using Godot;
using Rythoom.Adapter.Autoload;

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
    /// <summary>Model 기준 상대 경로 — 총 몸체(리시버) 상단에서 튀어나온 두꺼운
    /// 사각 플레이트 3개(UpdateBoostPlates). 산탄 강화 단계(0~3)만큼 약실 쪽부터
    /// 순서대로 하나씩 켜진다.</summary>
    [Export] public NodePath BoostPlate1Path = "Receiver/BoostPlate1";
    [Export] public NodePath BoostPlate2Path = "Receiver/BoostPlate2";
    [Export] public NodePath BoostPlate3Path = "Receiver/BoostPlate3";

    /// <summary>발사 반동 킥(트라우마 0~1) 감쇠 속도 — FpsController.Shake와 같은
    /// 트라우마-감쇠 패턴이지만 절대 타임스탬프 없이 매 프레임 델타만 누적/차감한다.
    /// 회전(RecoilKickDegrees)만으로 반동을 표현하면 회전축(모델 원점, 리시버 근처)에
    /// 가까운 개머리판/그립은 거의 안 움직이고 멀리 있는 총구만 크게 흔들려서
    /// "총구만 흔들린다"는 인상을 준다 — 위치 킥(특히 Y)은 총 전체에 똑같이
    /// 적용되는 평행이동이라 총 전체가 함께 반응하는 것처럼 보이게 해준다. 이건
    /// "화면(카메라) 반동"이 아니라 "총 모델 자체" 반동 — FpsController의 화면
    /// 흔들림/킥과는 독립적으로 존재하며, Apex Legends 피스키퍼의 펑 하고 확 튀는
    /// 연출을 참고해 감쇠를 빠르게(짧고 굵게), 킥 폭을 크게 잡았다.</summary>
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

    /// <summary>걷는 동안 총이 발걸음에 맞춰 흔들리는 뷰 바빙(Apex Legends 등 대부분의
    /// FPS가 쓰는 방식) — 가로 X=sin(phase), 세로 Y=sin(phase*2)인 리사주 곡선이라
    /// 한 걸음(가로 반 주기)마다 위아래로 두 번 튀는 실제 발걸음과 비슷한 궤적이
    /// 나온다. 위상은 정지 여부와 무관하게 계속 흐르되 이동 속도 비율만큼만
    /// 전진하므로(멈추면 사실상 정지) 다시 걸을 때 갑자기 끊긴 위상에서 재개되는
    /// 부자연스러움이 없고, 세기(BobIntensity)도 즉시 On/Off가 아니라 서서히 붙었다
    /// 빠지므로 멈출 때 뚝 끊기지 않는다.</summary>
    [Export] public float BobCyclesPerSecond = 1.8f;
    [Export] public float BobHorizontalAmplitude = 0.012f;
    [Export] public float BobVerticalAmplitude = 0.018f;
    [Export] public float BobRollDegrees = 1.0f;
    [Export] public float BobSmoothingPerSecond = 8f;

    /// <summary>재장전 모션 — 브레이크액션(총열 꺾기)으로 삽탄한 뒤 펌프 액션까지
    /// 이어지는 4단계. 진행률(progress, PlayerCombat.ShotgunReloadRemainingRatio
    /// 기반 — 과열로 2배 늘어난 재장전도 자동으로 맞춰짐) 구간을 넷으로 나눈다:
    /// 1) [0, BreakOpenPhaseEnd] 총열이 꺾여 열림.
    /// 2) [BreakOpenPhaseEnd, ShellLoadPhaseEnd] 열린 채로, 오른손이 약실 쪽으로
    ///    한 번 뻗어 셸 두 발(더블배럴이라 한 번에 2개)을 동시에 밀어넣는다 —
    ///    과열이든 아니든 항상 "한 번"만 반복(셸 개수를 다르게 두면 더블배럴
    ///    용량과 안 맞아 부자연스러움).
    /// 3) [ShellLoadPhaseEnd, BarrelClosePhaseEnd] 총열이 닫힘.
    /// 4) [BarrelClosePhaseEnd, 1] 펌프를 당겨 마무리하는 액션 — 평소엔 한 번,
    ///    과열이면 여러 번(OverheatPumpRackCycles) 반복해서 삽탄 개수는 같아도
    ///    과열 쪽이 더 버벅이는 것처럼 보이게 한다. 전체 틸트(숙임)/롤(총을
    ///    옆으로 눕혀 약실을 보여주는 각도, 총열이 열린 정도에 비례)도 과열
    ///    쪽이 더 크고, 좌우 흔들림도 추가된다.</summary>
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
    [Export] public float BreakOpenPhaseEnd = 0.15f;
    [Export] public float ShellLoadPhaseEnd = 0.45f;
    [Export] public float BarrelClosePhaseEnd = 0.6f;
    /// <summary>약실 목표 지점 — BarrelHinge 원점(피벗) 기준 로컬 Z 오프셋. 총열
    /// 메시(BarrelLeft/Right)는 힌지 기준 z=[-0.545, 0.005] 범위를 차지하므로,
    /// 이 값은 총열 뒤쪽 끝(z≈0)보다 살짝 더 리시버 쪽(양수)이어야 손/셸이
    /// 총열 튜브 안에 파묻히지 않는다. 이 오프셋을 매 프레임 힌지 각도만큼
    /// 직접 회전시켜 쓴다 — 그래야 총열이 얼마나 꺾여 열렸든(그리고 총이 롤로
    /// 얼마나 눕든, 이건 Model 전체가 같이 돌아서 자동으로 맞음) 손이 항상
    /// 실제 약실 위치를 향해 뻗는다.</summary>
    [Export] public float BreechReachOffsetZ = 0.03f;
    /// <summary>펌프 액션 한 번의 슬라이드 거리 — 평소 1회, 과열이면 여러 번 반복.</summary>
    [Export] public float PumpRackSlideDistance = 0.09f;
    [Export] public int NormalPumpRackCycles = 1;
    [Export] public int OverheatPumpRackCycles = 3;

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
    /// 진해지기만 하는 연속 곡선 — smoothstep+평평한 구간 조합은 경계선이 뚜렷하게
    /// 보인다는 피드백으로 되돌림. 평평한 구간이 없어 색이 어디서도 뚝 끊기지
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
    [Export] public float BoostPlateMaxEmissionEnergy = 2f;
    [Export] public float BoostPlateHumSpeed = 6f;
    [Export] public float BoostPlateHumAmount = 0.7f;

    private Node3D _model = null!;
    private Node3D _hands = null!;
    private Node3D _barrelHinge = null!;
    private Node3D _pump = null!;
    private Node3D _leftHand = null!;
    private Node3D _rightHand = null!;
    private Node3D _reloadShellPair = null!;
    private MeshInstance3D _barrelLeft = null!;
    private MeshInstance3D _barrelRight = null!;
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
        _restPosition = _model.Position;
        _restRotationDegrees = _model.RotationDegrees;
        _barrelHingeRestRotationDegrees = _barrelHinge.RotationDegrees;
        _pumpRestPosition = _pump.Position;
        _leftHandRestPosition = _leftHand.Position;
        _rightHandRestPosition = _rightHand.Position;

        // 두 총열이 원래 공유하던 gunmetal 머티리얼 대신, 총열 길이를 따라
        // 총구 쪽이 더 뜨겁게 그라데이션이 지는 전용 셰이더로 교체한다(리시버/
        // 트리거가드/탄창관은 원래 머티리얼을 그대로 유지하므로 안 건드림).
        _barrelHeatMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://resources/shaders/barrel_heat.gdshader") };
        _barrelHeatMaterial.SetShaderParameter("albedo_cold", HeatColdColor);
        _barrelHeatMaterial.SetShaderParameter("albedo_hot", HeatHotColor);
        _barrelHeatMaterial.SetShaderParameter("muzzle_bias", HeatMuzzleBias);
        _barrelHeatMaterial.SetShaderParameter("gradient_power", HeatGradientPower);
        _barrelHeatMaterial.SetShaderParameter("emission_max", HeatMaxEmissionEnergy);
        _barrelLeft.SetSurfaceOverrideMaterial(0, _barrelHeatMaterial);
        _barrelRight.SetSurfaceOverrideMaterial(0, _barrelHeatMaterial);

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

    /// <summary>리시버와 공유하던 bar_dark 머티리얼을 그대로 건드리면 로비 제단에
    /// 전시된 shotgun_model.tscn 사본까지 같이 빛나 버리므로, 플레이트마다
    /// 복제해서 독립적으로 켜고 끈다.</summary>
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

        hingeAngleDegrees = ComputeHingeAngleDegrees(progress);
        float openFraction = -hingeAngleDegrees / BreakOpenAngleDegrees;

        float loadProgress = Mathf.Clamp(
            Mathf.InverseLerp(BreakOpenPhaseEnd, ShellLoadPhaseEnd, progress), 0f, 0.999f);
        UpdateShellInsert(loadProgress, hingeAngleDegrees);

        int pumpCycles = overheated ? OverheatPumpRackCycles : NormalPumpRackCycles;
        float pumpProgress = Mathf.Clamp(Mathf.InverseLerp(BarrelClosePhaseEnd, 1f, progress), 0f, 0.999f);
        UpdatePumpRack(pumpProgress, pumpCycles);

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

    /// <summary>진행률 기준 총열 힌지 각도 — 여는 구간에서 0→-BreakOpenAngleDegrees,
    /// 삽탄 구간엔 열린 채 유지, 닫는 구간에서 다시 0으로, 그 이후(펌프 액션
    /// 단계)는 계속 닫힌 채(0) 유지. 여는 쪽은 SnapOut01(홱 튕겨 열리듯 빠르게
    /// 시작해 서서히 멈춤), 닫는 쪽은 SnapIn01(버티다가 마지막에 탁 닫힘)로
    /// 비대칭 스냅을 줘서 부드러운 SmoothStep보다 훨씬 기계적으로 보이게 한다.</summary>
    private float ComputeHingeAngleDegrees(float progress)
    {
        if (progress < BreakOpenPhaseEnd)
            return -BreakOpenAngleDegrees * SnapOut01(progress / BreakOpenPhaseEnd);
        if (progress < ShellLoadPhaseEnd)
            return -BreakOpenAngleDegrees;
        if (progress < BarrelClosePhaseEnd)
            return -BreakOpenAngleDegrees * (1f - SnapIn01((progress - ShellLoadPhaseEnd) / (BarrelClosePhaseEnd - ShellLoadPhaseEnd)));
        return 0f;
    }

    /// <summary>셸 두 발을 동시에 밀어넣는 단 한 번의 주기(빈손→약실까지 뻗어
    /// 밀어넣음→빈손). loadProgress는 총열이 열려 있는 삽탄 구간 안에서만 0~1로
    /// 흐르는 하위 진행률이라, 손 동작이 항상 "총열이 열린 동안"에만 일어난다.
    /// 목표 지점을 hingeAngleDegrees로 매번 다시 계산하므로(ComputeBreechTarget)
    /// 총열이 어느 각도로 열려 있든 손이 항상 그 실제 약실 위치를 향해 뻗는다.
    /// 셸은 반쯤 뻗었을 때부터 보였다가 약실에 닿는 순간(주기 중반) 사라진다.</summary>
    private void UpdateShellInsert(float loadProgress, float hingeAngleDegrees)
    {
        float reach = SnapEnvelope01(loadProgress, 0.18f, 0.18f);
        Vector3 breechTarget = ComputeBreechTarget(hingeAngleDegrees);
        _rightHand.Position = _rightHandRestPosition.Lerp(breechTarget, reach);
        _reloadShellPair.Visible = loadProgress is > 0.12f and < 0.6f;

        // 셸 자체도 총열이 꺾인 각도만큼 같이 기울여야 그 방향으로 넣는 것처럼
        // 보인다 — RightHand가 고정된 90도 회전을 갖고 있어서 힌지 회전을 그대로
        // 셸에 옮기면 축이 안 맞으므로, RightHand 기준(로컬)으로 변환한 회전을
        // ReloadShellPair에 얹는다: R_local = RightHand⁻¹ · Rx(hinge) · RightHand.
        // 이 컨젤게이션 덕분에 RightHand가 어떤 고정 회전을 갖든(축 대응을 손으로
        // 계산할 필요 없이) 셸이 정확히 총열과 같은 양만큼 기운다.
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

    /// <summary>펌프(및 그걸 쥔 왼손)를 cycles번 앞뒤로 슬라이드 — 평소 1번(가볍게
    /// 마무리), 과열이면 여러 번(버벅이며 다시 당기는 느낌)이라 삽탄 개수는
    /// 똑같아도 과열 쪽이 시각적으로 확실히 더 분주해 보인다.</summary>
    private void UpdatePumpRack(float pumpProgress, int cycles)
    {
        float cycleProgress = pumpProgress * cycles;
        float cyclePhase = cycleProgress - Mathf.Floor(cycleProgress);
        // 뒤로 당길 땐 힘주는 느낌으로 좀 더 걸리고, 앞으로 놓을 땐 탁 튕기듯
        // 아주 빠르게 — 실제 펌프 액션의 "철컥" 느낌에 가깝다.
        float slide = SnapEnvelope01(cyclePhase, 0.28f, 0.08f);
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
