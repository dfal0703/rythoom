using Godot;

namespace Rythoom.Adapter.Player;

/// <summary>
/// 플레이어 체력(2026-08-18 사용자 요청: "체력과 게임 목표 만들거야. 기본 체력은
/// 100"). 지금은 몬스터와 몸으로 부딪히는 접촉 데미지(PlayerHurtZone)가 유일한
/// 피해원이다.
///
/// 2026-08-18 재수정: "체력 0이하 되었을때 게임 정지 후 사망 연출 추가해주고" —
/// 체력이 0에 처음 도달하는 그 순간에만 Died를 한 번 발신한다(IsDead로 중복 방지
/// — TakeDamage 맨 위의 가드(CurrentHealth <= 0.0이면 조기 반환) 때문에 그 다음
/// 호출부터는 이 메서드 자체가 아예 실행되지 않으니 사실 이중 방어지만, 안전하게
/// 남겨둔다). 실제 사망 화면/일시정지는 DeathScreen(adapter/UI)이 이 신호를
/// 구독해서 처리 — 여기는 순수하게 체력 상태만 관리한다.
/// </summary>
public partial class PlayerHealth : Node
{
    [Export] public double MaxHealth = 100.0;

    public double CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    [Signal]
    public delegate void HealthChangedEventHandler(double current, double max);

    /// <summary>데미지를 받을 때마다(양수만) 발신 — ScreenFlash가 구독해서 화면을
    /// 빨갛게 잠깐 점등한다. 피해원이 늘어나도(예: 나중에 보스 공격) 여기만 거치면
    /// 자동으로 화면이 반응한다.</summary>
    [Signal]
    public delegate void DamagedEventHandler(double amount);

    /// <summary>체력이 0 이하가 되는 순간 한 번만 발신 — DeathScreen이 구독해서
    /// 게임을 멈추고 사망 화면을 띄운다.</summary>
    [Signal]
    public delegate void DiedEventHandler();

    public override void _Ready()
    {
        CurrentHealth = MaxHealth;
    }

    public void TakeDamage(double amount)
    {
        if (amount <= 0.0 || CurrentHealth <= 0.0)
            return;

        CurrentHealth = Mathf.Max(0.0, CurrentHealth - amount);
        GD.Print($"[PlayerHealth] {amount:F0} 데미지 — 체력 {CurrentHealth:F0}/{MaxHealth:F0}");
        EmitSignal(SignalName.Damaged, amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);

        if (CurrentHealth <= 0.0 && !IsDead)
        {
            IsDead = true;
            EmitSignal(SignalName.Died);
        }
    }
}
