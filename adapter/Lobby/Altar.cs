using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Adapter.Interaction;
using Rythoom.Adapter.Resources;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 무기 제단. 조준선을 이 제단에 대고 상호작용 키(F)를 누르면 이 제단의 무기를
/// 장착한다(GameManager.EquippedWeaponId 갱신) — 로비 무기 제단·포탈·보스 소환
/// 제단이 전부 같은 IInteractable 방식(조준 + F)을 쓴다.
///
/// 무기는 항상 하나만 장착돼 있는 단일 장비 개념이라 "해제" 상태가 없다 — 제단
/// 4개가 각각 고정된 무기 하나씩을 나타내고, 다른 제단에 가서 장착하면 그냥 바뀐다.
///
/// 받침대(Pedestal)는 중립적인 3D 환경 오브젝트로 두고, 무기 구분은 그 위에 뜬
/// 2D 빌보드 아이콘(Icon, Sprite3D)으로 표현한다. 아트가 들어오면 PlaceholderSprite
/// 대신 실제 아이콘 텍스처를 Icon에 넣으면 됨.
/// </summary>
public partial class Altar : Area3D, IInteractable
{
    [Export] public WeaponResource? Weapon;
    [Export] public NodePath IconPath = "Icon";

    public string InteractionName => Weapon?.DisplayName ?? "빈 제단";
    public bool CanInteract => Weapon is not null;

    public override void _Ready()
    {
        AddToGroup("interactable");
        SetupIcon();
    }

    public void Interact()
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
