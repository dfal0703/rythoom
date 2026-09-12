using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Player;

/// <summary>1인칭 샷건 모델 — 카메라 자식으로 붙어 항상 화면에 보이는 저폴리
/// 프리미티브 조립체(player.tscn 참고). 장착 무기가 샷건일 때만 보이고, 그동안은
/// 자리표시자였던 HandOrbs 구체를 대신 숨긴다(레이저/저격/근접은 아직 모델이 없어
/// 기존 구체를 그대로 보여준다).</summary>
public partial class ShotgunViewModel : Node3D
{
    private const string ShotgunWeaponId = "shotgun";

    [Export] public NodePath ModelPath = "Model";
    [Export] public NodePath HandsPath = "../Hands";

    /// <summary>발사 반동 킥(트라우마 0~1) 감쇠 속도 — FpsController.Shake와 같은
    /// 트라우마-감쇠 패턴이지만 절대 타임스탬프 없이 매 프레임 델타만 누적/차감한다.
    /// 회전(RecoilKickDegrees)만으로 반동을 표현하면 회전축(모델 원점, 리시버 근처)에
    /// 가까운 개머리판/그립은 거의 안 움직이고 멀리 있는 총구만 크게 흔들려서
    /// "총구만 흔들린다"는 인상을 준다 — 위치 킥(특히 Y)은 총 전체에 똑같이
    /// 적용되는 평행이동이라 총 전체가 함께 반응하는 것처럼 보이게 해준다.</summary>
    [Export] public float RecoilDecayPerSecond = 10f;
    [Export] public float RecoilKickDistanceZ = 0.08f;
    [Export] public float RecoilKickDistanceY = 0.06f;
    [Export] public float RecoilKickDegrees = 4f;

    private Node3D _model = null!;
    private Node3D _hands = null!;
    private GameManager _gameManager = null!;
    private FpsController _controller = null!;

    private Vector3 _restPosition;
    private Vector3 _restRotationDegrees;
    private float _recoilTrauma;

    public override void _Ready()
    {
        _model = GetNode<Node3D>(ModelPath);
        _hands = GetNode<Node3D>(HandsPath);
        _restPosition = _model.Position;
        _restRotationDegrees = _model.RotationDegrees;

        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.EquippedWeaponChanged += OnWeaponChanged;
        OnWeaponChanged(_gameManager.EquippedWeaponId);

        _controller = GetNode<FpsController>("../..");
        _controller.WeaponFired += OnWeaponFired;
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

    private void OnWeaponFired()
    {
        _recoilTrauma = Mathf.Min(1f, _recoilTrauma + 1f);
    }

    public override void _Process(double delta)
    {
        if (_recoilTrauma <= 0f)
            return;

        _recoilTrauma = Mathf.Max(0f, _recoilTrauma - RecoilDecayPerSecond * (float)delta);
        float amount = _recoilTrauma;

        _model.Position = _restPosition + new Vector3(0f, RecoilKickDistanceY * amount, RecoilKickDistanceZ * amount);
        Vector3 rot = _restRotationDegrees;
        rot.X -= RecoilKickDegrees * amount;
        _model.RotationDegrees = rot;

        if (_recoilTrauma <= 0f)
        {
            _model.Position = _restPosition;
            _model.RotationDegrees = _restRotationDegrees;
        }
    }
}
