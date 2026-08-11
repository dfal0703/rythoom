using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Adapter.Resources;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 제단. 플레이어가 트리거 존 안에 있는 동안 좌/우클릭으로 해당 원소를
/// 왼손/오른손에 할당(갱신 가능)한다. 실제 클릭 라우팅은 InputBuffer가
/// SetActiveAltar로 이 인스턴스를 등록해두고 처리한다 — 이 스크립트 자체는
/// 원시 입력을 직접 듣지 않는다.
///
/// Element가 비어있으면(null) "빈 제단" — 원소를 주는 대신, 클릭한 손의 원소를
/// 해제한다. 단 남은 한 손마저 비어있게 되는 경우(원소를 하나도 안 남기게 됨)는
/// 거부한다 — 최소 한 원소는 항상 장착돼 있어야 전투가 가능하다.
///
/// 받침대(Pedestal)는 중립적인 3D 환경 오브젝트로 두고, 원소 구분은 그 위에 뜬
/// 2D 빌보드 아이콘(Icon, Sprite3D)으로 표현한다 — HD2D 방식대로 환경은 3D,
/// 식별 요소는 2D 스프라이트로 분리. 아트가 들어오면 PlaceholderSprite 대신
/// 실제 아이콘 텍스처를 Icon에 넣으면 됨. 빈 제단은 아이콘이 없어 맨 받침대로만
/// 보이는 것 자체가 "비어있음"의 표시.
/// </summary>
public partial class Altar : Area3D, IAltar
{
    [Export] public ElementResource? Element;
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
        GD.Print(Element is not null
            ? $"[Altar] {Element.DisplayName} 제단 진입 — 좌/우클릭으로 할당"
            : "[Altar] 빈 제단 진입 — 좌/우클릭으로 해당 손의 원소 해제");
    }

    private void OnBodyExited(Node3D body)
    {
        if (!body.IsInGroup("player"))
            return;
        GetNode<InputBuffer>("/root/InputBuffer").ClearActiveAltar(this);
    }

    public void AssignElement(ClickInput click)
    {
        var gameManager = GetNode<GameManager>("/root/GameManager");

        if (Element is not null)
        {
            bool assigned = click == ClickInput.Left
                ? gameManager.SetLeftElement(Element.Id)
                : gameManager.SetRightElement(Element.Id);
            string assignHand = click == ClickInput.Left ? "왼손" : "오른손";
            GD.Print(assigned
                ? $"[Altar] {assignHand} <- {Element.DisplayName}"
                : $"[Altar] {assignHand} 할당 실패 — 반대쪽 손에 이미 {Element.DisplayName}이(가) 장착되어 있습니다.");
            return;
        }

        bool cleared = click == ClickInput.Left
            ? gameManager.ClearLeftElement()
            : gameManager.ClearRightElement();
        string hand = click == ClickInput.Left ? "왼손" : "오른손";
        GD.Print(cleared
            ? $"[Altar] {hand} 원소 해제"
            : $"[Altar] {hand} 해제 실패 — 마지막 남은 원소는 해제할 수 없습니다.");
    }

    private void SetupIcon()
    {
        if (Element is null || !HasNode(IconPath))
            return;
        if (GetNode(IconPath) is not Sprite3D icon)
            return;

        icon.Texture = PlaceholderSprite.OrbTexture;
        icon.Modulate = ElementColor.For(Element.Id);
        icon.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        icon.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        icon.Shaded = false;
    }
}
