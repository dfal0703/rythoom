using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.Player;

/// <summary>
/// 1인칭 뷰 손 자리표시자. 카메라 자식으로 붙어 화면 좌하단/우하단에 구체 두 개가
/// 떠 있는 형태 — 실제 손/무기 모델이 없어 임시로 이렇게 표현. 이제 양손이 서로 다른
/// 원소를 각각 드는 게 아니라 같은 무기 하나를 함께 들고 있는 모습이라("하나의 장비
/// 개념", 2026-08-14 사용자 요청) 두 구체가 항상 같은 색(장착 무기 색)으로 바뀐다 —
/// 왼쪽은 기본 공격(좌클릭), 오른쪽은 차지 공격(우클릭)을 쏘는 손이라는 의미만 남고
/// 표시 색 자체는 늘 같다.
/// </summary>
public partial class HandOrbs : Node3D
{
    [Export] public NodePath LeftOrbPath = "LeftOrb";
    [Export] public NodePath RightOrbPath = "RightOrb";

    private MeshInstance3D _leftOrb = null!;
    private MeshInstance3D _rightOrb = null!;

    public override void _Ready()
    {
        _leftOrb = GetNode<MeshInstance3D>(LeftOrbPath);
        _rightOrb = GetNode<MeshInstance3D>(RightOrbPath);

        var gameManager = GetNode<GameManager>("/root/GameManager");
        gameManager.EquippedWeaponChanged += SetOrbColors;

        // GameManager가 이미 기본 무기를 장착한 뒤에 이 노드가 생성되므로, 시그널을
        // 놓쳤을 수 있는 현재값을 한 번 직접 반영해둔다.
        SetOrbColors(gameManager.EquippedWeaponId);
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
