using Godot;
using Rythoom.Adapter.Interaction;

namespace Rythoom.Adapter.Player;

/// <summary>
/// "상호작용 키"(F)로 근처의 IInteractable을 조준해서 상호작용하는 공용 로직
/// (2026-08-18 사용자 요청: "오브젝트에 근접해서 오브젝트에 커서를 가져다 대면
/// ... 상호작용 창이 활성화 됨 ... 이 상태에서 F키를 누르면 활성화 되는거지").
/// 로비 무기 제단, 포탈, 보스 소환 제단이 전부 이 하나의 메커니즘으로
/// 통일된다 — 예전엔 제단=좌우클릭+트리거존(InputBuffer.SetActiveAltar), 포탈=몸으로
/// 부딪히면 자동 진입, 서로 다른 세 가지 방식이었다.
///
/// 물리 레이캐스트 대신 "거리 + 카메라 정면과의 각도" 방식으로 조준 여부를
/// 판단한다 — Area3D 콜라이더마다 레이캐스트 설정(CollideWithAreas 등)을 맞추는
/// 것보다 단순하고, 이 게임의 상호작용 오브젝트가 전부 트인 공간에 있어서 벽에
/// 가려지는 경우를 걱정할 필요가 없다. "interactable" 그룹에 등록된 IInteractable
/// 전부를 매 프레임 훑어, 사거리(MaxDistance) 안에서 카메라 정면과 가장 가까운
/// 각도(MaxAimAngleDegrees 이내)인 걸 고른다.
/// </summary>
public partial class PlayerInteraction : Node
{
    [Export] public float MaxDistance = 3.5f;
    [Export] public float MaxAimAngleDegrees = 25f;

    /// <summary>지금 조준 중인 대상 — InteractionPrompt가 매 프레임 폴링해서
    /// 안내창 내용을 그린다.</summary>
    public IInteractable? CurrentTarget { get; private set; }

    [Signal]
    public delegate void InteractionSucceededEventHandler();

    [Signal]
    public delegate void InteractionDeniedEventHandler();

    private FpsController _controller = null!;

    public override void _Ready()
    {
        _controller = GetParent<FpsController>();
    }

    public override void _Process(double delta)
    {
        CurrentTarget = FindBestTarget();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventKey { Keycode: Key.F, Pressed: true, Echo: false })
            return;
        if (CurrentTarget is not { } target)
            return;

        if (target.CanInteract)
        {
            target.Interact();
            EmitSignal(SignalName.InteractionSucceeded);
        }
        else
        {
            EmitSignal(SignalName.InteractionDenied);
        }

        GetViewport().SetInputAsHandled();
    }

    private IInteractable? FindBestTarget()
    {
        Vector3 origin = _controller.Camera.GlobalPosition;
        Vector3 forward = -_controller.Camera.GlobalTransform.Basis.Z;

        IInteractable? best = null;
        float bestAngle = MaxAimAngleDegrees;

        foreach (Node node in GetTree().GetNodesInGroup("interactable"))
        {
            if (node is not IInteractable interactable || node is not Node3D node3D)
                continue;

            Vector3 toObject = node3D.GlobalPosition - origin;
            float distance = toObject.Length();
            if (distance < 0.01f || distance > MaxDistance)
                continue;

            float angle = Mathf.RadToDeg(forward.AngleTo(toObject.Normalized()));
            if (angle >= bestAngle)
                continue;

            bestAngle = angle;
            best = interactable;
        }

        return best;
    }
}
