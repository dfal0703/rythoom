using Godot;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 좌/우클릭 입력을 감지해 무기 공격 시그널로 변환하는 Autoload. 이제 좌/우클릭은
/// 서로 다른 손(원소)을 가리키지 않는다 — 장비가 하나뿐인 무기 개념으로 바뀌면서
/// (2026-08-14 사용자 요청) 좌/우클릭은 같은 무기의 서로 다른 공격 방식이 됐다
/// (제안서: 좌클릭=기본 공격/단일 노트, 우클릭=차지 공격/롱노트). 그래서 신호도
/// 원소 ID 하나짜리 대칭 쌍이 아니라 버튼별로 의미가 다른 세 갈래로 나눴다 —
/// 좌클릭은 누르는 순간 즉시 끝나고(BasicAttackPressed), 우클릭은 누르고 있는
/// 동안이 곧 차지라 누름/뗌이 따로 있다(ChargeAttackPressed/Released).
///
/// 2026-08-18 재수정("상호작용 키" 통일, 사용자 요청) — 예전엔 제단 앞에 있으면
/// 클릭이 전투 대신 무기 장착으로 라우팅됐지만(SetActiveAltar/ClearActiveAltar),
/// 무기 제단이 IInteractable(F키 상호작용)로 옮겨가면서 그 라우팅이 더 이상
/// 필요 없어져 제거했다 — 이제 클릭은 항상 전투 시그널이다.
///
/// R키는 재장전 요청(ReloadPressed, 2026-08-14 사용자 요청) — 지금은 산탄총만
/// 반응한다(SkillCaster.RequestReload).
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
