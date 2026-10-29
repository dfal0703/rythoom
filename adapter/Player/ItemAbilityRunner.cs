using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Core.Items;

namespace Rythoom.Adapter.Player;

/// <summary>
/// 쿨타임마다 저절로 발동하는 아이템("시간 정지", "유도 미사일")의 타이머를 돌린다. 전투 중에만 흐르고(일시정지
/// 중에는 _Process가 안 불려 같이 멈춘다), 아이템이 없으면 타이머를 0으로 둔다 — 얻은 순간부터 쿨타임을 센다.
/// 미사일은 쏠 몬스터가 사거리 안에 없으면 쿨타임이 찬 채로 기다렸다가 몬스터가 생기는 즉시 나간다.
/// ItemBar가 CooldownRatio로 "얼마나 찼는지"를 그린다. 플레이어 씬의 자식 노드다(발사 위치가 플레이어).
/// </summary>
public partial class ItemAbilityRunner : Node
{
    private GameManager _gameManager = null!;
    private Node3D _player = null!;
    private double _timeStopTimer;
    private double _missileTimer;

    public override void _Ready()
    {
        AddToGroup(Groups.ItemAbilityRunner);
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _player = GetParent<Node3D>();
    }

    /// <summary>쿨타임이 찬 비율(0~1) — 쿨타임이 있는 아이템이 아니거나 아직 없으면 0.</summary>
    public double CooldownRatio(ItemKind item)
    {
        if (ItemEffects.CooldownSecondsOf(item) is not { } cooldown)
            return 0.0;

        double elapsed = item switch
        {
            ItemKind.TimeStop => _timeStopTimer,
            ItemKind.Missile => _missileTimer,
            _ => 0.0,
        };
        return System.Math.Clamp(elapsed / cooldown, 0.0, 1.0);
    }

    public override void _Process(double delta)
    {
        if (_gameManager.CurrentState != GameFlowState.Combat)
            return;

        var items = _gameManager.Progression.Items;

        int timeStop = items.LevelOf(ItemKind.TimeStop);
        if (timeStop <= 0)
            _timeStopTimer = 0.0;
        else
        {
            _timeStopTimer += delta;
            if (_timeStopTimer >= ItemEffects.TimeStopCooldownSeconds)
            {
                _timeStopTimer = 0.0;
                _gameManager.StartTimeStop(ItemEffects.TimeStopDurationSeconds(timeStop));
            }
        }

        int missile = items.LevelOf(ItemKind.Missile);
        if (missile <= 0)
            _missileTimer = 0.0;
        else
        {
            _missileTimer = System.Math.Min(_missileTimer + delta, ItemEffects.MissileCooldownSeconds);
            if (_missileTimer >= ItemEffects.MissileCooldownSeconds
                && HomingMissile.LaunchVolley(_player, ItemEffects.MissileCount(missile), ItemEffects.MissileDamage))
                _missileTimer = 0.0;
        }
    }
}
