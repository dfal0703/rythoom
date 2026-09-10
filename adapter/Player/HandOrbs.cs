using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.Player;

/// <summary>1인칭 뷰 손 자리표시자 — 카메라 자식으로 붙어 화면 좌하단/우하단에
/// 구체 두 개를 띄운다(실제 손/무기 모델 없는 임시 표현). 양손이 같은 무기를
/// 함께 드는 모습이라 두 구체는 항상 장착 무기 색으로 같이 바뀐다 — 왼쪽은
/// 기본 공격(좌클릭), 오른쪽은 차지 공격(우클릭) 손이라는 의미만 다르다.</summary>
public partial class HandOrbs : Node3D
{
    [Export] public NodePath LeftOrbPath = "LeftOrb";
    [Export] public NodePath RightOrbPath = "RightOrb";

    private MeshInstance3D _leftOrb = null!;
    private MeshInstance3D _rightOrb = null!;
    private GameManager _gameManager = null!;

    public override void _Ready()
    {
        _leftOrb = GetNode<MeshInstance3D>(LeftOrbPath);
        _rightOrb = GetNode<MeshInstance3D>(RightOrbPath);

        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.EquippedWeaponChanged += SetOrbColors;

        // GameManager가 이미 기본 무기를 장착한 뒤에 이 노드가 생성되므로, 시그널을
        // 놓쳤을 수 있는 현재값을 한 번 직접 반영해둔다.
        SetOrbColors(_gameManager.EquippedWeaponId);
    }

    /// <summary>GameManager(Autoload)는 씬 전환에도 안 죽으므로 구독 해제가 필수 —
    /// 안 하면 죽은 인스턴스가 이벤트에 계속 매달려 있다가 다음 무기 장착 때 이미
    /// 해제된 _leftOrb/_rightOrb를 건드려 예외를 던지고, C# 멀티캐스트 이벤트
    /// 특성상 그 뒤 등록된 구독자(SheetMusicPanel 등) 호출까지 연쇄로 끊긴다.</summary>
    public override void _ExitTree()
    {
        _gameManager.EquippedWeaponChanged -= SetOrbColors;
    }

    private void SetOrbColors(string? weaponId)
    {
        var color = ElementColor.For(weaponId);
        SetOrbColor(_leftOrb, color);
        SetOrbColor(_rightOrb, color);
    }

    private static void SetOrbColor(MeshInstance3D orb, Color color)
    {
        orb.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 0.6f,
        };
    }
}
