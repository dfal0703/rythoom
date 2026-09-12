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
    /// 트라우마-감쇠 패턴이지만 절대 타임스탬프 없이 매 프레임 델타만 누적/차감한다.</summary>
    [Export] public float RecoilDecayPerSecond = 10f;
    [Export] public float RecoilKickDistance = 0.05f;
    [Export] public float RecoilKickDegrees = 7f;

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

        _model.Position = _restPosition + new Vector3(0f, 0f, RecoilKickDistance * amount);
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
