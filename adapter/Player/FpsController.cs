using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Player;

/// <summary>
/// 1인칭 이동 + 시점 조작. 기획서상 "WASD 이동, 마우스 시점, 좌우클릭 공격" 중
/// 이동/시점만 담당 (공격은 PlayerCombat.cs). CharacterBody3D + Jolt Physics 사용.
///
/// 이동 키는 우선 raw keycode로 처리 — 리바인딩이 필요해지면
/// Project Settings > Input Map에 move_forward/back/left/right 액션을 만들고
/// Input.IsActionPressed(...)로 교체할 것.
///
/// ESC로 마우스 캡처를 푸는 것은 PauseMenu.cs(Autoload)가 전역으로 담당 — 여기서는
/// SettingsManager의 마우스 감도 배율만 반영한다.
/// </summary>
public partial class FpsController : CharacterBody3D
{
    [Export] public float MoveSpeed = 6.0f;
    [Export] public float MouseSensitivity = 0.003f;
    [Export] public float Gravity = 20.0f;
    [Export] public NodePath CameraPath = "Camera3D";

    /// <summary>플레이어가 물리적으로 오를 수 있는 최대 경사(도). CharacterBody3D 기본값(45도)
    /// 대신 명시적으로 설정 — ProceduralArena.PlayerMaxWalkableSlope(비율 0.75 ≈ 36.87도)와
    /// 반드시 같은 값으로 맞춰야 한다. 안 맞으면 지형에 갈색으로 "여기까지만 오를 수 있다"고
    /// 표시한 것과 실제로 물리적으로 오를 수 있는 경사가 어긋난다(2026-08-13).</summary>
    [Export] public float FloorMaxAngleDegrees = 36.87f;

    /// <summary>PlayerCombat이 레이캐스트 원점으로 참조.</summary>
    public Camera3D Camera { get; private set; } = null!;

    /// <summary>"충격탄" 스킬(shotgun_impact, 2026-08-14 사용자 요청) 관성 비행
    /// 지속시간 — 이동안은 _PhysicsProcess의 WASD 이동이 Velocity를 덮어쓰지 않고,
    /// 발사 반동으로 받은 속도가 중력만 받으며 그대로 유지된다(포물선 궤적). 이
    /// 값이 곧 "날아갈때 잠시 무적" + "몬스터 충돌만 무시"의 최소 지속시간이기도
    /// 하다(IsInvincible, LaunchImpact 참고).</summary>
    [Export] public float ImpactFlightSeconds = 0.5f;

    /// <summary>몬스터와 이 거리 이내면 아직 "겹쳐 있다"고 보고 몬스터 충돌 복구를
    /// 미룬다("몬스터 끼임 방지", 2026-08-14 사용자 요청) — 플레이어 캡슐 반지름
    /// (0.4)과 몬스터 캡슐 반지름을 넉넉히 더한 값.</summary>
    [Export] public float ImpactStuckCheckRadius = 1.2f;

    /// <summary>ImpactFlightSeconds가 다 지나도 0 밑으로는 안 내려가는 카운트다운 —
    /// 0보다 크면 아직 관성 비행 중이라는 뜻.</summary>
    private float _impactFlightTimer;

    /// <summary>지금 "monster" 그룹 전체와 충돌 예외가 걸려 있는 중인지 — 비행이
    /// 끝나도 몬스터와 겹쳐 있으면(IsOverlappingAnyMonster) 이 상태를 계속 유지한다.</summary>
    private bool _impactMonsterCollisionIgnored;

    /// <summary>비행/몬스터 충돌 무시 중인지 — 2026-08-14 기준 플레이어가 데미지를
    /// 받는 시스템 자체가 아직 없어서 지금은 아무도 이 값을 읽지 않지만, 나중에
    /// 플레이어 피격 판정이 생기면 여기를 먼저 확인해서 무적을 지키면 된다("날아갈때
    /// 잠시 무적", 사용자 요청).</summary>
    public bool IsInvincible => _impactFlightTimer > 0f || _impactMonsterCollisionIgnored;

    private SettingsManager? _settings;
    private float _sensitivityMultiplier = 1.0f;

    /// <summary>2026-08-18 사용자 요청: "탄 발사시 조금의 화면 흔들림을 넣어줘.
    /// (산탄총에만 적용)" → 재수정: "카메라 흔들림이 전혀 안느껴져. 다시" —
    /// SkillCaster.FireShotgunPellets/FireShotgunMines가 Shake()를 호출한다.
    /// 처음엔 카메라 "위치"만, 그것도 트라우마를 제곱해서 흔들었더니(0.25 트라우마
    /// → 제곱하면 0.0625, 여기에 5cm를 곱하면 3mm 수준) 사실상 안 보일 정도로
    /// 미세했다 — 재작성: 위치 오프셋을 훨씬 키우고(그것도 제곱이 아니라 트라우마
    /// 값 그대로 선형으로 적용), FPS 카메라 흔들림에서 훨씬 체감이 큰 "회전"
    /// 흔들림(롤+요 잔떨림)을 추가했다. 마우스 시점이 실제로 쓰는 축은 피치(Camera.
    /// Rotation.X, RotateX로 상대 회전+클램프)뿐이라 그 축은 절대 안 건드리고, 다른
    /// 코드가 전혀 안 쓰는 Y(요)·Z(롤) 축에만 흔들림을 얹는다 — 그래서 마우스
    /// 입력과 절대 충돌(드리프트)하지 않는다.</summary>
    [Export] public float ShakeDecayPerSecond = 6f;
    [Export] public float ShakeMaxOffset = 0.16f;
    [Export] public float ShakeMaxRollDegrees = 3.5f;
    [Export] public float ShakeMaxYawDegrees = 1.8f;

    private float _shakeTrauma;
    private Vector3 _cameraBasePosition;

    public override void _Ready()
    {
        FloorMaxAngle = Mathf.DegToRad(FloorMaxAngleDegrees);

        Camera = GetNode<Camera3D>(CameraPath);
        Input.MouseMode = Input.MouseModeEnum.Captured;
        _cameraBasePosition = Camera.Position;

        _settings = GetNode<SettingsManager>("/root/SettingsManager");
        _sensitivityMultiplier = _settings.MouseSensitivity;
        _settings.SettingsChanged += () => _sensitivityMultiplier = _settings.MouseSensitivity;
    }

    /// <summary>화면 흔들림 한 번 추가(누적, 최대 1) — SkillCaster가 산탄총을 쏠
    /// 때마다 호출.</summary>
    public void Shake(float trauma)
    {
        _shakeTrauma = Mathf.Min(1f, _shakeTrauma + trauma);
    }

    public override void _Process(double delta)
    {
        if (_shakeTrauma <= 0f)
            return;

        _shakeTrauma = Mathf.Max(0f, _shakeTrauma - ShakeDecayPerSecond * (float)delta);
        float amount = _shakeTrauma;
        double now = Time.GetTicksMsec() / 1000.0;

        float offsetX = Flicker(now * 45.0) * ShakeMaxOffset * amount;
        float offsetY = Flicker(now * 45.0 + 5.7) * ShakeMaxOffset * amount;
        Camera.Position = _cameraBasePosition + new Vector3(offsetX, offsetY, 0f);

        var rot = Camera.Rotation;
        rot.Y = Flicker(now * 35.0 + 4.1) * Mathf.DegToRad(ShakeMaxYawDegrees) * amount;
        rot.Z = Flicker(now * 35.0 + 1.3) * Mathf.DegToRad(ShakeMaxRollDegrees) * amount;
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

    /// <summary>서로 배수 관계가 아닌 세 사인파를 더한 값(대략 -1~1) — AmmoHud.Flicker와
    /// 같은 방식으로 불규칙한 떨림을 흉내낸다.</summary>
    private static float Flicker(double t) => (float)(
        System.Math.Sin(t * 1.0) * 0.5 +
        System.Math.Sin(t * 1.7 + 1.7) * 0.3 +
        System.Math.Sin(t * 2.9 + 0.4) * 0.2);

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            float sensitivity = MouseSensitivity * _sensitivityMultiplier;
            RotateY(-motion.Relative.X * sensitivity);
            Camera.RotateX(-motion.Relative.Y * sensitivity);
            var rot = Camera.Rotation;
            rot.X = Mathf.Clamp(rot.X, Mathf.DegToRad(-89f), Mathf.DegToRad(89f));
            Camera.Rotation = rot;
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

            velocity.X = moveDir.X * MoveSpeed;
            velocity.Z = moveDir.Z * MoveSpeed;
        }

        Velocity = velocity;
        MoveAndSlide();

        if (_impactMonsterCollisionIgnored && _impactFlightTimer <= 0f && !IsOverlappingAnyMonster())
        {
            _impactMonsterCollisionIgnored = false;
            SetMonsterCollisionIgnored(false);
        }
    }

    /// <summary>"충격탄" 스킬(SkillCaster.ActivateShotgunImpact)이 발사 직후 호출 —
    /// launchVelocity(보통 바라보는 방향의 반대) 방향으로 즉시 튕겨나가고,
    /// ImpactFlightSeconds 동안 그 관성이 유지된다("공중 점프 잡기술"의 기반). 같은
    /// 시간 동안 "monster" 그룹과의 물리 충돌을 무시해서(지형/장애물은 그대로 막힘)
    /// 날아가다 몬스터에 걸려 멈추지 않는다.</summary>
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
        foreach (Node node in GetTree().GetNodesInGroup("monster"))
        {
            if (node is not PhysicsBody3D body)
                continue;
            if (ignored)
                AddCollisionExceptionWith(body);
            else
                RemoveCollisionExceptionWith(body);
        }
    }

    /// <summary>"몬스터 끼임 방지"(2026-08-14 사용자 요청) — 비행이 끝나도 아직
    /// 몬스터와 겹쳐 있으면(ImpactStuckCheckRadius 이내) 충돌 예외를 바로 풀지
    /// 않는다. 겹친 채로 충돌을 복구하면 물리 엔진이 그 순간의 깊은 관통을 한
    /// 프레임 만에 밀어내려다 튕기거나 서로 끼이는 문제가 생기기 때문 — 겹침이
    /// 완전히 풀릴 때까지 매 프레임 다시 확인한다.</summary>
    private bool IsOverlappingAnyMonster()
    {
        foreach (Node node in GetTree().GetNodesInGroup("monster"))
        {
            if (node is not Node3D body)
                continue;
            if (body.GlobalPosition.DistanceTo(GlobalPosition) <= ImpactStuckCheckRadius)
                return true;
        }
        return false;
    }
}
