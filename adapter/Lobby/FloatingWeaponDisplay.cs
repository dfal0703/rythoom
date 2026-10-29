using Godot;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 제단 위에 세워둔 무기 모델을 둥실둥실 띄워서 보여주고, Y축(좌우)만 플레이어를
/// 따라 돈다 — 다만 총구가 플레이어를 정면으로 겨누게 하면 총 옆모습(가장 알아보기
/// 쉬운 실루엣)이 안 보이고 끝부분만 보여서 어색하다. 그래서 "정면이 플레이어를
/// 향하는" 각도에서 90도 튼, "옆면이 플레이어를 향하는" 각도로 따라가게 한다.
/// 세워둔 기울기(X축 고정 각도)는 그대로 유지.
/// </summary>
public partial class FloatingWeaponDisplay : Node3D
{
    [Export] public float BobAmplitude = 0.12f;
    [Export] public float BobSpeed = 1.1f;

    private Vector3 _basePosition;
    private float _fixedTiltDegrees;
    private Node3D _player = null!;
    private double _time;

    public override void _Ready()
    {
        _basePosition = Position;
        _fixedTiltDegrees = RotationDegrees.X;

        _player = GetTree().GetFirstNodeInGroup(Groups.Player) as Node3D
            ?? throw new System.InvalidOperationException("[FloatingWeaponDisplay] \"player\" 그룹 노드를 찾을 수 없음");
    }

    public override void _Process(double delta)
    {
        _time += delta;
        Position = _basePosition + new Vector3(0f, Mathf.Sin((float)_time * BobSpeed) * BobAmplitude, 0f);

        Vector3 toPlayer = _player.GlobalPosition - GlobalPosition;
        toPlayer.Y = 0f;
        if (toPlayer.LengthSquared() < 0.0001f)
            return; // 플레이어가 거의 같은 자리 — 방향이 정의되지 않으니 이번 프레임은 건너뛴다.

        float facingYaw = Mathf.Atan2(GlobalPosition.X - _player.GlobalPosition.X, GlobalPosition.Z - _player.GlobalPosition.Z);
        float sidewaysYaw = facingYaw + Mathf.Pi / 2f;
        RotationDegrees = new Vector3(_fixedTiltDegrees, Mathf.RadToDeg(sidewaysYaw), 0f);
    }
}
