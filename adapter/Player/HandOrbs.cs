using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.Player;

/// <summary>
/// 1인칭 뷰 손 자리표시자. 카메라 자식으로 붙어 화면 좌하단/우하단에 구체 두 개가
/// 떠 있는 형태 — 실제 손/무기 모델이 없어 임시로 이렇게 표현. 좌클릭/우클릭에
/// 할당된 원소가 바뀔 때마다(GameManager 시그널) 구체 색을 갱신한다.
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
        gameManager.LeftElementChanged += id => SetOrbColor(_leftOrb, id);
        gameManager.RightElementChanged += id => SetOrbColor(_rightOrb, id);

        // GameManager가 이미 기본 로드아웃을 정한 뒤에 이 노드가 생성되므로,
        // 시그널을 놓쳤을 수 있는 현재값을 한 번 직접 반영해둔다.
        SetOrbColor(_leftOrb, gameManager.LeftElementId);
        SetOrbColor(_rightOrb, gameManager.RightElementId);
    }

    private static void SetOrbColor(MeshInstance3D orb, string? elementId)
    {
        var color = ElementColor.For(elementId);
        orb.MaterialOverride = new StandardMaterial3D
        {
            AlbedoColor = color,
            EmissionEnabled = true,
            Emission = color,
            EmissionEnergyMultiplier = 0.6f,
        };
    }
}
