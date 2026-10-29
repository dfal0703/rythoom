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
/// 받침대(Pedestal)는 중립적인 3D 환경 오브젝트로 두고, 무기 구분은 기본적으로 그
/// 위에 뜬 2D 빌보드 아이콘(Icon, Sprite3D)으로 표현한다. 실제 3D 모델이 있는
/// 무기(지금은 샷건뿐 — ShotgunViewModel과 같은 res://scenes/shotgun_model.tscn을
/// 재사용)는 아이콘 대신 그 모델을 받침대 위에 세워서 보여준다. 다른 무기는 모델이
/// 생기기 전까지 계속 PlaceholderSprite 아이콘을 쓴다.
/// </summary>
public partial class Altar : Area3D, IInteractable
{
    private const string ShotgunWeaponId = "shotgun";
    private const string ShotgunModelScenePath = "res://scenes/shotgun_model.tscn";
    private const string FloatingWeaponDisplayScenePath = "res://scenes/floating_weapon_display.tscn";

    /// <summary>받침대(높이 1.0) 위에서 모델이 떠 있는 기준 높이 — 45도로 눕히면
    /// 개머리판 쪽 끝이 원점보다 한참 아래로 내려가므로, 그 끝이 받침대에 파묻히지
    /// 않고 확실히 위에 뜨도록 기존 아이콘(y=1.4)보다 더 높게 잡았다.</summary>
    private static readonly Vector3 ShotgunModelPosition = new(0f, 1.55f, 0f);

    /// <summary>세로로 45도 기울여 받침대에 기대 세워둔 것처럼 보이게 한다 — X축
    /// 회전만으로는 총구가 살짝 뒤(-Z)로 눕고 개머리판 쪽이 앞(+Z, 플레이어가
    /// 다가오는 방향)으로 오는데, 이게 오히려 받침대에 기대 세운 자연스러운 각도가
    /// 된다. Y축(좌우)은 FloatingWeaponDisplay가 매 프레임 플레이어 쪽으로 갱신하므로
    /// 여기서는 0으로 시작.</summary>
    private static readonly Vector3 ShotgunModelRotationDegrees = new(45f, 0f, 0f);

    private static PackedScene? _shotgunModelScene;
    private static PackedScene? _floatingDisplayScene;

    [Export] public WeaponResource? Weapon;
    [Export] public NodePath IconPath = "Icon";

    public string InteractionName => Weapon?.DisplayName ?? "빈 제단";
    public bool CanInteract => Weapon is not null;

    public override void _Ready()
    {
        AddToGroup(Groups.Interactable);
        if (Weapon?.Id == ShotgunWeaponId)
            SetupShotgunModel();
        else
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

    /// <summary>임시 원형 아이콘 대신 실제 샷건 모델을 받침대 위에 세운다 — Icon
    /// 노드는 그대로 씬에 남지만 안 쓰므로 숨긴다. FloatingWeaponDisplay를 붙여서
    /// 둥실둥실 뜨는 느낌 + 플레이어를 따라 도는 방향을 더한다(1인칭 뷰모델
    /// 쪽에는 안 붙임 — 거긴 ShotgunViewModel이 이미 자기 위치/회전을 관리해서
    /// 겹치면 서로 덮어씀).</summary>
    private void SetupShotgunModel()
    {
        if (HasNode(IconPath) && GetNode(IconPath) is Sprite3D icon)
            icon.Visible = false;

        _shotgunModelScene ??= GD.Load<PackedScene>(ShotgunModelScenePath);
        _floatingDisplayScene ??= GD.Load<PackedScene>(FloatingWeaponDisplayScenePath);

        // 인스턴스에 이미 붙어 있는 스크립트를 나중에 SetScript로 바꿔치기하면 그
        // 시점에 기존 C# 래퍼가 무효화돼(ObjectDisposedException) 곧바로 이어지는
        // Position 대입이 죽는다 — 그래서 스크립트는 항상 floating_weapon_display.tscn에
        // 미리 붙여두고, 여기서는 그 인스턴스에 모델을 자식으로 얹기만 한다.
        var display = _floatingDisplayScene.Instantiate<Node3D>();
        display.Position = ShotgunModelPosition;
        display.RotationDegrees = ShotgunModelRotationDegrees;

        var model = _shotgunModelScene.Instantiate<Node3D>();
        display.AddChild(model);

        AddChild(display);
    }
}
