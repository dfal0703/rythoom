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

    /// <summary>버그 수정(2026-08-18, "타이틀로 갔다 다시 들어오면 무기 교체가
    /// 안돼 ... 손 색상이랑 악보가 안바뀜"): GameManager는 Autoload라 씬이 바뀌어도
    /// 안 죽는데, 이 구독 해제가 빠져 있었다 — 씬이 바뀔 때마다(로비↔배틀맵↔타이틀)
    /// 죽은 HandOrbs 인스턴스의 SetOrbColors가 GameManager.EquippedWeaponChanged에
    /// 계속 매달려 있다가, 다음 무기 장착 때 이미 해제된 _leftOrb/_rightOrb를
    /// 건드리며 예외를 던졌다. C# 멀티캐스트 이벤트는 구독자 하나가 예외를 던지면
    /// 그 뒤에 등록된 구독자(SheetMusicPanel.OnLoadoutChanged 등)는 아예 호출되지
    /// 않는다 — 그래서 손 색상뿐 아니라 악보까지 함께 안 바뀌는 것처럼 보였다.
    /// SheetMusicPanel/LobbyRoot는 이미 이 패턴대로 구독 해제하고 있었는데
    /// HandOrbs만 빠져 있었다.</summary>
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
