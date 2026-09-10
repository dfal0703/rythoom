using Godot;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 좌/우클릭·R키 입력을 감지해 무기 시그널로 변환하는 Autoload. 좌클릭은 기본
/// 공격(누르는 즉시 끝, BasicAttackPressed), 우클릭은 차지 공격(누름/뗌이 따로,
/// ChargeAttackPressed/Released) — 둘 다 같은 무기의 서로 다른 공격 방식이다.
/// 클릭은 항상 전투 시그널이며(제단 상호작용은 IInteractable/F키로 별도 처리),
/// R키는 재장전 요청(ReloadPressed) — 지금은 산탄총만 반응한다.
/// </summary>
public partial class InputBuffer : Node
{
    [Signal]
    public delegate void BasicAttackPressedEventHandler(string weaponId);

    [Signal]
    public delegate void ChargeAttackPressedEventHandler(string weaponId);

    [Signal]
    public delegate void ChargeAttackReleasedEventHandler(string weaponId);

    [Signal]
    public delegate void ReloadPressedEventHandler(string weaponId);

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key)
        {
            HandleReloadKey(key);
            return;
        }

        if (@event is not InputEventMouseButton mb)
            return;

        bool isLeft = mb.ButtonIndex == MouseButton.Left;
        bool isRight = mb.ButtonIndex == MouseButton.Right;
        if (!isLeft && !isRight)
            return;

        var gameManager = GetNode<GameManager>("/root/GameManager");
        string? weaponId = gameManager.EquippedWeaponId;
        if (weaponId is null)
            return;

        if (isLeft)
        {
            // 기본 공격은 누르는 순간 즉시 끝(단일 노트) — 뗄 때는 할 일이 없다.
            if (mb.Pressed)
                EmitSignal(SignalName.BasicAttackPressed, weaponId);
            return;
        }

        EmitSignal(mb.Pressed ? SignalName.ChargeAttackPressed : SignalName.ChargeAttackReleased, weaponId);
    }

    private void HandleReloadKey(InputEventKey key)
    {
        // Echo(키 반복 입력)는 무시 — 누르고 있다고 재장전을 여러 번 요청할 필요 없음
        // (AmmoMagazine.StartReload 자체도 중복 호출에 안전하지만, 신호 스팸을 막는다).
        if (!key.Pressed || key.Echo || key.PhysicalKeycode != Key.R)
            return;

        var gameManager = GetNode<GameManager>("/root/GameManager");
        if (gameManager.EquippedWeaponId is { } weaponId)
            EmitSignal(SignalName.ReloadPressed, weaponId);
    }
}
