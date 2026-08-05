using Godot;

namespace Rythoom.Adapter.Player;

/// <summary>
/// 1인칭 이동 + 시점 조작. 기획서상 "WASD 이동, 마우스 시점, 좌우클릭 공격" 중
/// 이동/시점만 담당 (공격은 PlayerCombat.cs). CharacterBody3D + Jolt Physics 사용.
///
/// 이동 키는 우선 raw keycode로 처리 — 리바인딩이 필요해지면
/// Project Settings > Input Map에 move_forward/back/left/right 액션을 만들고
/// Input.IsActionPressed(...)로 교체할 것.
/// </summary>
public partial class FpsController : CharacterBody3D
{
    [Export] public float MoveSpeed = 6.0f;
    [Export] public float MouseSensitivity = 0.003f;
    [Export] public float Gravity = 20.0f;
    [Export] public NodePath CameraPath = "Camera3D";

    /// <summary>PlayerCombat이 레이캐스트 원점으로 참조.</summary>
    public Camera3D Camera { get; private set; } = null!;

    public override void _Ready()
    {
        Camera = GetNode<Camera3D>(CameraPath);
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventMouseMotion motion && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            RotateY(-motion.Relative.X * MouseSensitivity);
            Camera.RotateX(-motion.Relative.Y * MouseSensitivity);
            var rot = Camera.Rotation;
            rot.X = Mathf.Clamp(rot.X, Mathf.DegToRad(-89f), Mathf.DegToRad(89f));
            Camera.Rotation = rot;
        }

        if (@event is InputEventKey { Keycode: Key.Escape, Pressed: true })
        {
            Input.MouseMode = Input.MouseMode == Input.MouseModeEnum.Captured
                ? Input.MouseModeEnum.Visible
                : Input.MouseModeEnum.Captured;
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        Vector3 velocity = Velocity;
        velocity.Y -= Gravity * (float)delta;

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

        Velocity = velocity;
        MoveAndSlide();
    }
}
