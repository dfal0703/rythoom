using System;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Core.Items;

namespace Rythoom.Adapter.Player;

/// <summary>1인칭 이동 + 시점 조작(공격은 PlayerCombat.cs). CharacterBody3D +
/// Jolt Physics 사용. 이동 키는 raw keycode로 처리 — 리바인딩이 필요해지면 Input
/// Map 액션(move_forward 등)으로 교체할 것. ESC 마우스 캡처 해제는 PauseMenu
/// (Autoload)가 전역으로 담당하고, 여기서는 SettingsManager의 마우스 감도 배율만
/// 반영한다.</summary>
public partial class FpsController : CharacterBody3D
{
    [Export] public float MoveSpeed = 6.0f;
    [Export] public float MouseSensitivity = 0.003f;
    [Export] public float Gravity = 20.0f;
    [Export] public NodePath CameraPath = "Camera3D";

    /// <summary>플레이어가 물리적으로 오를 수 있는 최대 경사(도) — CharacterBody3D
    /// 기본값(45도) 대신 명시적으로 설정. ProceduralArena.PlayerMaxWalkableSlope
    /// (비율 0.75 ≈ 36.87도)와 반드시 같은 값으로 맞춰야 한다 — 안 맞으면 지형의
    /// 갈색 표시와 실제로 오를 수 있는 경사가 어긋난다.</summary>
    [Export] public float FloorMaxAngleDegrees = 36.87f;

    /// <summary>PlayerCombat이 레이캐스트 원점으로 참조.</summary>
    public Camera3D Camera { get; private set; } = null!;

    /// <summary>"충격탄" 스킬(shotgun_impact) 관성 비행 지속시간 — 이 동안은
    /// _PhysicsProcess의 WASD 이동이 Velocity를 덮어쓰지 않고, 발사 반동 속도가
    /// 중력만 받으며 유지된다(포물선 궤적). "날아갈 때 잠시 무적" + "몬스터 충돌만
    /// 무시"의 최소 지속시간이기도 하다(IsInvincible, LaunchImpact 참고).</summary>
    [Export] public float ImpactFlightSeconds = 0.5f;

    /// <summary>몬스터와 이 거리 이내면 아직 "겹쳐 있다"고 보고 충돌 복구를
    /// 미룬다(몬스터 끼임 방지) — 플레이어 캡슐 반지름(0.4)과 몬스터 캡슐 반지름을
    /// 넉넉히 더한 값.</summary>
    [Export] public float ImpactStuckCheckRadius = 1.2f;

    /// <summary>ImpactFlightSeconds가 다 지나도 0 밑으로는 안 내려가는 카운트다운 —
    /// 0보다 크면 아직 관성 비행 중이라는 뜻.</summary>
    private float _impactFlightTimer;

    /// <summary>지금 "monster" 그룹 전체와 충돌 예외가 걸려 있는 중인지 — 비행이
    /// 끝나도 몬스터와 겹쳐 있으면(IsOverlappingAnyMonster) 이 상태를 계속 유지한다.</summary>
    private bool _impactMonsterCollisionIgnored;

    /// <summary>비행/몬스터 충돌 무시 중인지 — 아직 플레이어 피격 판정이 없어
    /// 지금은 아무도 읽지 않지만, 나중에 추가되면 여기를 먼저 확인해 무적을
    /// 지키면 된다.</summary>
    public bool IsInvincible => _impactFlightTimer > 0f || _impactMonsterCollisionIgnored;

    private SettingsManager? _settings;
    private float _sensitivityMultiplier = 1.0f;

    /// <summary>이동 속도가 잠깐 오르는 동안(TemporarySpeedBoostEnvelope) 시야각(FOV)이 이만큼(도) 넓어진다 — 빨라진
    /// 느낌을 주는 연출. SpeedFovResponse는 시야각이 목표를 따라가는 빠르기(클수록 빠름).</summary>
    [Export] public float SpeedFovKickDegrees = 7f;
    [Export] public float SpeedFovResponse = 7f;

    private float _baseFov;

    /// <summary>산탄총 발사 시 카메라 흔들림(SkillCaster.FireShotgunPellets/
    /// FireShotgunMines가 Shake() 호출) — 위치 오프셋에 더해 회전(롤+요) 흔들림을
    /// 준다. 마우스 시점이 실제로 쓰는 축은 피치(Camera.Rotation.X)뿐이라 그 축은
    /// 건드리지 않고, 다른 코드가 안 쓰는 Y(요)·Z(롤) 축에만 흔들림을 얹어서
    /// 마우스 입력과 충돌(드리프트)하지 않는다.</summary>
    [Export] public float ShakeDecayPerSecond = 6f;
    [Export] public float ShakeMaxOffset = 0.16f;
    [Export] public float ShakeMaxRollDegrees = 3.5f;
    [Export] public float ShakeMaxYawDegrees = 1.8f;

    private float _shakeTrauma;
    private Vector3 _cameraBasePosition;

    /// <summary>화면 전체가 위로 튀었다 가라앉는 방향성 반동 킥 — 무작위 흔들림인
    /// Shake와 별개로 얹힌다. 마우스 피치(Camera.Rotation.X)에 절대값을 덮어쓰지
    /// 않고 RotateX 델타만 더해서, 회복 중에도 마우스 조작과 그대로 합성되고
    /// 연사 중 여러 번 쌓이면 반동이 누적된다.</summary>
    [Export] public float RecoilKickDegrees = 4.5f;
    [Export] public float RecoilRecoverySpeed = 11f;

    private float _recoilPitchOffset;

    /// <summary>Shake()가 호출될 때마다 발신되는 "무기 발사됨" 신호 — 인자는 반동
    /// 강도 배율(1=평소, 차지 공격일수록 SkillCaster가 더 큰 값을 넘김). 화면
    /// 흔들림과 별개로 ShotgunViewModel의 총 모델 반동 킥 애니메이션을 트리거하는
    /// 데 쓰인다.</summary>
    public event Action<float>? WeaponFired;

    public override void _Ready()
    {
        FloorMaxAngle = Mathf.DegToRad(FloorMaxAngleDegrees);

        Camera = GetNode<Camera3D>(CameraPath);
        Input.MouseMode = Input.MouseModeEnum.Captured;
        _cameraBasePosition = Camera.Position;

        _settings = GetNode<SettingsManager>("/root/SettingsManager");
        _sensitivityMultiplier = _settings.MouseSensitivity;
        _settings.SettingsChanged += OnSettingsChanged;

        _gameManager = GetNode<GameManager>("/root/GameManager");
        _baseFov = Camera.Fov;
    }

    public override void _ExitTree()
    {
        if (_settings is not null)
            _settings.SettingsChanged -= OnSettingsChanged;
    }

    private void OnSettingsChanged() => _sensitivityMultiplier = _settings!.MouseSensitivity;

    private GameManager _gameManager = null!;
    private PlayerHealth? _playerHealth;

    private PlayerHealth? Health => _playerHealth ??= GetNodeOrNull<PlayerHealth>("Health");

    /// <summary>"재장전 질주" 아이템의 이동 속도 배율 — 산탄총을 재장전하는 동안만 1보다 크다.</summary>
    private double ReloadSpeedMultiplier => _gameManager.WeaponReloading
        ? 1.0 + ItemEffects.ReloadSpeedBonus(_gameManager.Progression.Items.LevelOf(ItemKind.ShotgunReloadSpeed))
        : 1.0;

    /// <summary>스탯 제단의 이동 속도 보너스(와 "질주" 아이템의 피격 가속, "재장전 질주" 아이템의 재장전 중 가속)가 반영된 실제 이동 속도(m/s).</summary>
    public float EffectiveMoveSpeed =>
        MoveSpeed * (float)(_gameManager.Progression.Stats.MoveSpeedMultiplier * (Health?.HitSpeedMultiplier ?? 1.0) * ReloadSpeedMultiplier);

    /// <summary>잠깐 켜지는 이동 속도 증가(질주·재장전 질주)가 화면에 얼마나 드러나야 하는지(0~1) — 시야각 확장(FOV)과 바람
    /// 줄기(SpeedWindEffect)가 이 값 하나를 같이 본다. 스탯으로 오른 이동 속도처럼 늘 켜져 있는 증가는 해당하지 않는다.</summary>
    public float TemporarySpeedBoostEnvelope =>
        (float)Math.Max(Health?.HitSpeedEnvelope ?? 0.0, ReloadSpeedMultiplier > 1.0 ? 1.0 : 0.0);

    /// <summary>화면 흔들림 한 번 추가(누적, 최대 1) + 방향성 반동 킥 — SkillCaster가
    /// 산탄총을 쏠 때마다 호출. recoilStrength(1=평소)는 화면 흔들림에는 영향을 안
    /// 주고 WeaponFired 구독자(ShotgunViewModel의 총 모델 반동)에게만 전달된다.</summary>
    public void Shake(float trauma, float recoilStrength = 1f)
    {
        _shakeTrauma = Mathf.Min(1f, _shakeTrauma + trauma);

        float kick = Mathf.DegToRad(RecoilKickDegrees);
        _recoilPitchOffset += kick;
        Camera.RotateX(kick);
        ClampCameraPitch();

        WeaponFired?.Invoke(recoilStrength);
    }

    public override void _Process(double delta)
    {
        UpdateShake((float)delta);
        UpdateRecoilPitch((float)delta);
        UpdateSpeedFov((float)delta);
    }

    /// <summary>잠깐 이동 속도가 오르는 동안 시야각을 SpeedFovKickDegrees만큼 넓혔다가 돌려놓는다.</summary>
    private void UpdateSpeedFov(float delta)
    {
        float target = _baseFov + SpeedFovKickDegrees * TemporarySpeedBoostEnvelope;
        if (Mathf.Abs(Camera.Fov - target) < 0.02f)
        {
            Camera.Fov = target;
            return;
        }
        Camera.Fov = Mathf.Lerp(Camera.Fov, target, 1f - Mathf.Exp(-SpeedFovResponse * delta));
    }

    /// <summary>무작위 카메라 흔들림 — trauma를 시간에 따라 감쇠시키며 위치/요/롤을
    /// 노이즈로 흔들다가 0에 도달하면 기준 자세로 되돌린다.</summary>
    private void UpdateShake(float delta)
    {
        if (_shakeTrauma <= 0f)
            return;

        _shakeTrauma = Mathf.Max(0f, _shakeTrauma - ShakeDecayPerSecond * delta);
        float amount = _shakeTrauma;
        double now = Time.GetTicksMsec() / 1000.0;

        float offsetX = FlickerNoise.Value(now * 45.0) * ShakeMaxOffset * amount;
        float offsetY = FlickerNoise.Value(now * 45.0 + 5.7) * ShakeMaxOffset * amount;
        Camera.Position = _cameraBasePosition + new Vector3(offsetX, offsetY, 0f);

        var rot = Camera.Rotation;
        rot.Y = FlickerNoise.Value(now * 35.0 + 4.1) * Mathf.DegToRad(ShakeMaxYawDegrees) * amount;
        rot.Z = FlickerNoise.Value(now * 35.0 + 1.3) * Mathf.DegToRad(ShakeMaxRollDegrees) * amount;
        Camera.Rotation = rot;

        if (_shakeTrauma <= 0f)
        {
            Camera.Position = _cameraBasePosition;
            var restRot = Camera.Rotation;
            restRot.Y = 0f;
            restRot.Z = 0f;
            Camera.Rotation = restRot;
        }
    }

    /// <summary>Shake()가 얹은 반동 킥 오프셋을 지수적으로 회복시킨다.</summary>
    private void UpdateRecoilPitch(float delta)
    {
        if (_recoilPitchOffset <= 0f)
            return;

        float decayed = _recoilPitchOffset * Mathf.Exp(-RecoilRecoverySpeed * delta);
        Camera.RotateX(decayed - _recoilPitchOffset);
        ClampCameraPitch();

        _recoilPitchOffset = decayed > Mathf.DegToRad(0.01f) ? decayed : 0f;
    }

    private void ClampCameraPitch()
    {
        var rot = Camera.Rotation;
        rot.X = Mathf.Clamp(rot.X, Mathf.DegToRad(-89f), Mathf.DegToRad(89f));
        Camera.Rotation = rot;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            float sensitivity = MouseSensitivity * _sensitivityMultiplier;
            RotateY(-motion.Relative.X * sensitivity);
            Camera.RotateX(-motion.Relative.Y * sensitivity);
            ClampCameraPitch();
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        Vector3 velocity = Velocity;
        velocity.Y -= Gravity * (float)delta;

        if (_impactFlightTimer > 0f)
        {
            // 관성 비행 중엔 WASD가 속도를 덮어쓰지 않는다 — 안 그러면 발사 반동으로
            // 받은 속도가 다음 물리 프레임에 바로 취소돼서 순간이동처럼만 보인다.
            // 수직 속도는 위에서 이미 중력을 받았으므로 자연스러운 포물선이 나온다.
            _impactFlightTimer -= (float)delta;
        }
        else
        {
            Vector2 inputDir = Vector2.Zero;
            if (Input.IsKeyPressed(Key.W)) inputDir.Y += 1;
            if (Input.IsKeyPressed(Key.S)) inputDir.Y -= 1;
            if (Input.IsKeyPressed(Key.A)) inputDir.X -= 1;
            if (Input.IsKeyPressed(Key.D)) inputDir.X += 1;
            inputDir = inputDir.Normalized();

            Vector3 forward = -GlobalTransform.Basis.Z;
            Vector3 right = GlobalTransform.Basis.X;
            Vector3 moveDir = (forward * inputDir.Y + right * inputDir.X);
            if (moveDir.LengthSquared() > 0)
                moveDir = moveDir.Normalized();

            float speed = EffectiveMoveSpeed;
            velocity.X = moveDir.X * speed;
            velocity.Z = moveDir.Z * speed;
        }

        Velocity = velocity;
        MoveAndSlide();

        if (_impactMonsterCollisionIgnored && _impactFlightTimer <= 0f && !IsOverlappingAnyMonster())
        {
            _impactMonsterCollisionIgnored = false;
            SetMonsterCollisionIgnored(false);
        }
    }

    /// <summary>"충격탄" 스킬(SkillCaster.ActivateShotgunImpact) 발사 직후 호출 —
    /// launchVelocity 방향으로 즉시 튕겨나가 ImpactFlightSeconds 동안 관성이
    /// 유지된다. 같은 시간 동안 "monster" 그룹과의 물리 충돌을 무시해서(지형/
    /// 장애물은 그대로 막힘) 날아가다 몬스터에 걸려 멈추지 않는다.</summary>
    public void LaunchImpact(Vector3 launchVelocity)
    {
        Velocity = launchVelocity;
        _impactFlightTimer = ImpactFlightSeconds;

        if (!_impactMonsterCollisionIgnored)
        {
            _impactMonsterCollisionIgnored = true;
            SetMonsterCollisionIgnored(true);
        }
    }

    /// <summary>"monster" 그룹(Enemy._Ready 참고) 전부에 대해 이 몸과의 충돌 예외를
    /// 걸거나(ignored=true) 푼다 — CollisionLayer/Mask 자체를 바꾸는 대신 이
    /// CharacterBody3D 하나의 예외 목록만 건드리므로, Projectile/ShotgunMine/
    /// TickDamageEffect가 쓰는 Area3D 피격 판정(레이어 기반, "damageable" 그룹)에는
    /// 전혀 영향을 주지 않는다.</summary>
    private void SetMonsterCollisionIgnored(bool ignored)
    {
        foreach (Node node in GetTree().GetNodesInGroup(Groups.Monster))
        {
            if (node is not PhysicsBody3D body)
                continue;
            if (ignored)
                AddCollisionExceptionWith(body);
            else
                RemoveCollisionExceptionWith(body);
        }
    }

    /// <summary>비행이 끝나도 몬스터와 겹쳐 있으면(ImpactStuckCheckRadius 이내)
    /// 충돌 예외를 바로 풀지 않는다(몬스터 끼임 방지) — 겹친 채로 복구하면 물리
    /// 엔진이 그 순간의 깊은 관통을 한 프레임 만에 밀어내려다 튕기거나 서로
    /// 끼인다. 겹침이 완전히 풀릴 때까지 매 프레임 다시 확인한다.</summary>
    private bool IsOverlappingAnyMonster()
    {
        foreach (Node node in GetTree().GetNodesInGroup(Groups.Monster))
        {
            if (node is not Node3D body)
                continue;
            if (body.GlobalPosition.DistanceTo(GlobalPosition) <= ImpactStuckCheckRadius)
                return true;
        }
        return false;
    }
}
