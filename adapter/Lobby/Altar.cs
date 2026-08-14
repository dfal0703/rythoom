using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Adapter.Resources;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 무기 제단. 플레이어가 트리거 존 안에 있는 동안 좌/우클릭 아무거나 누르면 이 제단의
/// 무기를 장착한다(GameManager.EquippedWeaponId 갱신). 실제 클릭 라우팅은 InputBuffer가
/// SetActiveAltar로 이 인스턴스를 등록해두고 처리한다 — 이 스크립트 자체는 원시 입력을
/// 직접 듣지 않는다.
///
/// 예전 원소 제단은 왼손/오른손에 각각 배정하는 "양손" 개념이라 "빈 제단으로 해제"
/// 기능이 있었지만, 무기는 항상 하나만 장착돼 있는 단일 장비 개념이라(2026-08-14
/// 사용자 요청) 그런 해제 상태 자체가 없다 — 제단 4개가 각각 고정된 무기 하나씩을
/// 나타내고, 다른 제단에 가서 장착하면 그냥 바뀐다.
///
/// 받침대(Pedestal)는 중립적인 3D 환경 오브젝트로 두고, 무기 구분은 그 위에 뜬
/// 2D 빌보드 아이콘(Icon, Sprite3D)으로 표현한다 — 원소 제단과 같은 방식. 아트가
/// 들어오면 PlaceholderSprite 대신 실제 아이콘 텍스처를 Icon에 넣으면 됨.
/// </summary>
public partial class Altar : Area3D, IAltar
{
    [Export] public WeaponResource? Weapon;
    [Export] public NodePath IconPath = "Icon";

    public override void _Ready()
    {
        BodyEntered += OnBodyEntered;
        BodyExited += OnBodyExited;
        SetupIcon();
    }

    private void OnBodyEntered(Node3D body)
    {
        if (!body.IsInGroup("player"))
            return;
        GetNode<InputBuffer>("/root/InputBuffer").SetActiveAltar(this);
        GD.Print(Weapon is not null
            ? $"[Altar] {Weapon.DisplayName} 제단 진입 — 클릭으로 장착"
            : "[Altar] 무기가 배정되지 않은 제단입니다(에디터에서 Weapon을 설정하세요).");
    }

    private void OnBodyExited(Node3D body)
    {
        if (!body.IsInGroup("player"))
            return;
        GetNode<InputBuffer>("/root/InputBuffer").ClearActiveAltar(this);
    }

    public void Equip()
    {
        if (Weapon is null)
            return;

        GetNode<GameManager>("/root/GameManager").SetEquippedWeapon(Weapon.Id);
        GD.Print($"[Altar] 장착 <- {Weapon.DisplayName}");
    }

    private void SetupIcon()
    {
        if (Weapon is null || !HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
            return;
        SpriteBillboard.ApplyTo(icon, PlaceholderSprite.OrbTexture, ElementColor.For(Weapon.Id));
    }
}
