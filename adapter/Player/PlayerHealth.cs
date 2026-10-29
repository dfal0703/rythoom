using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Core.Combat;
using Rythoom.Core.Items;

namespace Rythoom.Adapter.Player;

/// <summary>플레이어 체력 관리. 현재 유일한 피해원은 몬스터 접촉 데미지
/// (PlayerHurtZone). 체력이 0 이하로 떨어지는 순간에만 Died를 한 번 발신하고
/// (IsDead로 중복 방지), 실제 사망 화면/일시정지 처리는 DeathScreen이 이 신호를
/// 구독해서 담당한다 — 여기는 체력 상태만 관리한다.
///
/// 스탯 제단(GameManager.Progression.Stats)의 효과 중 체력에 관한 셋을 여기서 적용한다 —
/// 최대 체력(기본값 + 보너스, 늘어난 만큼 즉시 회복), 초당 체력 재생, 받는 피해 배율(방어력).
/// 최대 체력은 GameManager.StatsChanged를 받을 때 다시 계산한다.
///
/// 아이템 "보호막"은 Shield로 체력과 별도로 들고 있다 — 피해는 방어력 배율을 거친 뒤 보호막이 먼저
/// 흡수하고 남은 만큼만 체력이 깎인다. 쿨타임마다 보호막이 최대치로 다시 채워진다(쿨타임은 _Process의
/// delta 누적이라 일시정지 중에는 멈춘다). "흡혈"은 Heal로 체력을 채운다. "부활"은 체력이 0이 되는
/// 순간 Died를 발신하는 대신 부활 횟수를 하나 쓰고(TryRevive) 체력 일부로 되살아나 잠시 무적이 되며
/// 주변 몬스터를 밀어낸다. 스탯 "회피 확률"은 피해를 통째로 피하고(Dodged 신호), 아이템 "질주"는 피해를 받으면
/// 잠시 이동 속도를 올린다(HitSpeedMultiplier — FpsController가 읽는다). 독가시 덤불(PoisonThornBush)이 거는
/// 중독(ApplyPoison)은 PoisonBush.TickSeconds마다 지속 피해를 주고, 보호막과 회피를 무시하지만 부활 직후의 무적은
/// 통한다.</summary>
public partial class PlayerHealth : Node
{
    /// <summary>스탯 보너스를 뺀 기본 최대 체력 — 에디터에서 조정하는 값. 보너스가 붙은 실제
    /// 최대 체력은 시작 후 이 필드가 같은 값으로 갱신되어 읽는 쪽(HealthBar 등)은 그대로 쓰면 된다.</summary>
    [Export] public double MaxHealth = 100.0;

    public double CurrentHealth { get; private set; }
    public bool IsDead { get; private set; }

    /// <summary>지금 남은 보호막(체력과 별도, 피해를 먼저 흡수한다).</summary>
    public double Shield { get; private set; }

    /// <summary>보호막이 채워지는 최대치 — 보호막 아이템이 없으면 0.</summary>
    public double MaxShield { get; private set; }

    [Signal]
    public delegate void HealthChangedEventHandler(double current, double max);

    /// <summary>데미지를 받을 때마다(양수만) 발신 — ScreenFlash가 구독해서 화면을
    /// 빨갛게 잠깐 점등한다. 피해원이 늘어나도(예: 나중에 보스 공격) 여기만 거치면
    /// 자동으로 화면이 반응한다.</summary>
    [Signal]
    public delegate void DamagedEventHandler(double amount);

    /// <summary>회피 확률 스탯으로 피해를 피했을 때 — ScreenFlash가 구독해서 화면을 잠깐 푸르게 점등한다.</summary>
    [Signal]
    public delegate void DodgedEventHandler();

    /// <summary>중독이 걸리거나 풀릴 때 발신(걸리면 true) — ScreenFlash가 화면 가장자리를 초록빛으로 물들인다.</summary>
    [Signal]
    public delegate void PoisonChangedEventHandler(bool poisoned);

    /// <summary>체력이 0 이하가 되는 순간 한 번만 발신 — DeathScreen이 구독해서
    /// 게임을 멈추고 사망 화면을 띄운다.</summary>
    [Signal]
    public delegate void DiedEventHandler();

    private GameManager _gameManager = null!;
    private double _baseMaxHealth;
    private double _shieldTimer;
    private double _invulnerableSeconds;
    private double _hitSpeedSeconds;
    private int _shieldLevel;
    private double _poisonDps;
    private double _poisonRemaining;
    private double _poisonTickTimer;
    private bool _poisonActive;

    /// <summary>지금 중독 상태인지.</summary>
    public bool IsPoisoned => _poisonActive;

    /// <summary>이동 속도에 곱하는 배율 — "질주" 아이템으로 피해를 받은 뒤 지속시간 동안만 1보다 크다.</summary>
    public double HitSpeedMultiplier => _hitSpeedSeconds > 0.0
        ? 1.0 + ItemEffects.HitSpeedBonus(_gameManager.Progression.Items.LevelOf(ItemKind.HitSpeed))
        : 1.0;

    /// <summary>"질주" 효과의 화면 연출 세기(0~1) — 효과가 도는 동안은 1, 끝나기 직전 HitSpeedFadeOutSeconds 동안 0으로
    /// 줄어든다. 켜질 때는 바로 1이라, 받는 쪽(FpsController)이 서서히 따라가도록 다듬는다.</summary>
    public double HitSpeedEnvelope => _hitSpeedSeconds <= 0.0
        ? 0.0
        : System.Math.Min(1.0, _hitSpeedSeconds / ItemEffects.HitSpeedFadeOutSeconds);

    /// <summary>무적 시간(부활 직후, 충격탄 시전)이 남아 있는지.</summary>
    public bool IsInvulnerable => _invulnerableSeconds > 0.0;

    /// <summary>seconds초 동안 무적이 된다 — 이미 무적이면 남은 시간이 더 긴 쪽으로 이어진다.</summary>
    public void GrantInvulnerability(double seconds)
    {
        if (IsDead || seconds <= 0.0)
            return;
        _invulnerableSeconds = Mathf.Max(_invulnerableSeconds, seconds);
    }

    public override void _Ready()
    {
        _baseMaxHealth = MaxHealth;
        CurrentHealth = MaxHealth;

        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.StatsChanged += OnStatsChanged;
        _gameManager.ItemsChanged += OnItemsChanged;
        OnStatsChanged();
        OnItemsChanged();
    }

    public override void _ExitTree()
    {
        _gameManager.StatsChanged -= OnStatsChanged;
        _gameManager.ItemsChanged -= OnItemsChanged;
    }

    /// <summary>아이템이 바뀌었을 때(획득·강화·새 판 초기화) — 보호막 단계가 달라졌을 때만 보호막을 새 최대치로 즉시 채우고
    /// 쿨타임을 처음부터 센다(다른 아이템을 얻는다고 보호막이 공짜로 다시 차지 않게). 아이템이 없으면 보호막도 없다.</summary>
    private void OnItemsChanged()
    {
        int level = _gameManager.Progression.Items.LevelOf(ItemKind.Shield);
        if (level != _shieldLevel)
        {
            _shieldLevel = level;
            MaxShield = ItemEffects.ShieldAmount(level);
            RefillShield();
        }
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
    }

    private void RefillShield()
    {
        Shield = MaxShield;
        _shieldTimer = 0.0;
    }

    /// <summary>체력을 amount만큼 회복한다(최대 체력까지). 죽었거나 0 이하면 아무 일도 안 한다.</summary>
    public void Heal(double amount)
    {
        if (amount <= 0.0 || IsDead || CurrentHealth >= MaxHealth)
            return;

        CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
    }

    /// <summary>스탯 보너스가 바뀌었을 때 최대 체력을 다시 계산한다 — 늘었으면 늘어난 만큼 현재
    /// 체력도 채우고, 줄었으면(새 판 초기화) 현재 체력이 최대를 넘지 않게 자른다.</summary>
    private void OnStatsChanged()
    {
        if (IsDead)
            return;

        double newMax = _baseMaxHealth + _gameManager.Progression.Stats.MaxHealthBonus;
        double gained = newMax - MaxHealth;
        MaxHealth = newMax;
        CurrentHealth = gained > 0.0
            ? Mathf.Min(MaxHealth, CurrentHealth + gained)
            : Mathf.Min(CurrentHealth, MaxHealth);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
    }

    public override void _Process(double delta)
    {
        if (IsDead)
            return;

        if (_invulnerableSeconds > 0.0)
            _invulnerableSeconds -= delta;
        if (_hitSpeedSeconds > 0.0)
            _hitSpeedSeconds -= delta;
        TickPoison(delta);
        TickShield(delta);

        double regen = _gameManager.Progression.Stats.HealthRegenPerSecond;
        if (regen <= 0.0 || CurrentHealth >= MaxHealth)
            return;

        CurrentHealth = Mathf.Min(MaxHealth, CurrentHealth + regen * delta);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
    }

    /// <summary>보호막 쿨타임을 센다 — 쿨타임이 차면 남아 있던 보호막까지 포함해 최대치로 다시 채운다.</summary>
    private void TickShield(double delta)
    {
        int level = _gameManager.Progression.Items.LevelOf(ItemKind.Shield);
        if (level <= 0)
            return;

        _shieldTimer += delta;
        if (_shieldTimer < ItemEffects.ShieldCooldownSeconds(level))
            return;

        RefillShield();
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
    }

    public void TakeDamage(double amount)
    {
        amount *= _gameManager.Progression.Stats.DamageTakenMultiplier;
        if (amount <= 0.0 || CurrentHealth <= 0.0 || _invulnerableSeconds > 0.0)
            return;

        if (GD.Randf() < _gameManager.Progression.Stats.DodgeChance)
        {
            EmitSignal(SignalName.Dodged);
            return;
        }

        if (_gameManager.Progression.Items.LevelOf(ItemKind.HitSpeed) > 0)
            _hitSpeedSeconds = ItemEffects.HitSpeedDurationSeconds;

        if (Shield > 0.0)
        {
            double absorbed = Mathf.Min(Shield, amount);
            Shield -= absorbed;
            amount -= absorbed;
            if (amount <= 0.0)
            {
                EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
                return;
            }
        }

        CurrentHealth = Mathf.Max(0.0, CurrentHealth - amount);
        GD.Print($"[PlayerHealth] {amount:F1} 데미지 — 체력 {CurrentHealth:F0}/{MaxHealth:F0}");
        EmitSignal(SignalName.Damaged, amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);

        CheckDeath();
    }

    /// <summary>체력이 0이 되었으면 부활 아이템을 쓰고, 없으면 사망 처리한다.</summary>
    private void CheckDeath()
    {
        if (CurrentHealth > 0.0 || IsDead)
            return;
        if (TryRevive())
            return;

        IsDead = true;
        ClearPoison();
        EmitSignal(SignalName.Died);
    }

    /// <summary>중독을 건다(독가시 덤불) — 이미 걸려 있으면 지속시간을 갱신한다(세기는 더 센 쪽).</summary>
    public void ApplyPoison(double damagePerSecond, double seconds)
    {
        if (IsDead || damagePerSecond <= 0.0 || seconds <= 0.0)
            return;

        _poisonDps = _poisonActive ? Mathf.Max(_poisonDps, damagePerSecond) : damagePerSecond;
        _poisonRemaining = Mathf.Max(_poisonRemaining, seconds);
        if (!_poisonActive)
        {
            _poisonActive = true;
            _poisonTickTimer = 0.0;
            EmitSignal(SignalName.PoisonChanged, true);
        }
    }

    private void ClearPoison()
    {
        _poisonRemaining = 0.0;
        _poisonDps = 0.0;
        if (!_poisonActive)
            return;

        _poisonActive = false;
        EmitSignal(SignalName.PoisonChanged, false);
    }

    private void TickPoison(double delta)
    {
        if (!_poisonActive)
            return;

        _poisonRemaining -= delta;
        _poisonTickTimer += delta;
        if (_poisonTickTimer >= PoisonBush.TickSeconds)
        {
            _poisonTickTimer -= PoisonBush.TickSeconds;
            TakePoisonDamage(_poisonDps * PoisonBush.TickSeconds);
        }

        if (_poisonRemaining <= 0.0)
            ClearPoison();
    }

    /// <summary>중독 틱 피해 — 방어력 배율만 받고 회피·보호막·"질주" 발동은 거치지 않는다.</summary>
    private void TakePoisonDamage(double amount)
    {
        amount *= _gameManager.Progression.Stats.DamageTakenMultiplier;
        if (amount <= 0.0 || CurrentHealth <= 0.0 || _invulnerableSeconds > 0.0)
            return;

        CurrentHealth = Mathf.Max(0.0, CurrentHealth - amount);
        EmitSignal(SignalName.HealthChanged, CurrentHealth, MaxHealth);
        CheckDeath();
    }

    /// <summary>부활 아이템이 남아 있으면 하나 쓰고 최대 체력의 일부로 되살아난다 — 잠시 무적이 되고(그동안
    /// TakeDamage가 무시된다) 주변 몬스터를 밀어낸다. 없으면 false.</summary>
    private bool TryRevive()
    {
        var items = _gameManager.Progression.Items;
        if (items.LevelOf(ItemKind.Revive) <= 0)
            return false;

        int remaining = items.Consume(ItemKind.Revive);
        CurrentHealth = MaxHealth * ItemEffects.ReviveHealthFraction;
        ClearPoison();
        _invulnerableSeconds = ItemEffects.ReviveInvulnerableSeconds;
        RefillShield();
        // 아이템 바를 다시 그린다(부활 단계가 하나 줄었다).
        _gameManager.EmitSignal(GameManager.SignalName.ItemsChanged);
        ShoveNearbyMonsters();

        NoticeCenter.Of(this).Push(
            remaining > 0 ? $"부활했습니다! (남은 부활 {remaining}회)" : "부활했습니다!", NoticeCenter.QuestCompleteColor);
        return true;
    }

    private void ShoveNearbyMonsters()
    {
        Vector3 origin = (GetParent() as Node3D)?.GlobalPosition ?? Vector3.Zero;
        foreach (Node node in GetTree().GetNodesInGroup(Groups.Monster))
        {
            if (node is Enemy enemy && enemy.GlobalPosition.DistanceTo(origin) <= ItemEffects.ReviveShoveRadius)
                enemy.Shove(origin, (float)ItemEffects.ReviveShoveSpeed);
        }
    }
}
