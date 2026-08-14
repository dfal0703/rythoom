using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Resources;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Autoload;

public enum GameFlowState
{
    Title,
    Lobby,
    Combat,
    WaveClear,
}

/// <summary>
/// 전역 게임 흐름 상태 보관용 Autoload. 실제 상태 "전이" 규칙은 Godot State Charts
/// 애드온(addons/godot_state_charts)으로 별도 구성 예정 — 이 클래스는 현재 상태,
/// 원소 데이터(.tres) 로딩, 로비에서 고른 원소 2종 같은 세션 데이터를 들고 있는 저장소 역할.
/// </summary>
public partial class GameManager : Node
{
    private static readonly string[] ElementResourcePaths =
    {
        "res://resources/elements/fire.tres",
        "res://resources/elements/holy.tres",
        "res://resources/elements/wind.tres",
        "res://resources/elements/earth.tres",
    };

    private static readonly string[] WeaponResourcePaths =
    {
        "res://resources/weapons/shotgun.tres",
        "res://resources/weapons/laser.tres",
        "res://resources/weapons/sniper.tres",
        "res://resources/weapons/melee.tres",
    };

    public GameFlowState CurrentState { get; private set; } = GameFlowState.Title;

    /// <summary>로비 제단에서 장착한 무기 ID. 예전엔 왼손/오른손에 각각 원소를 드는
    /// "양손" 개념이었지만, 이제 "하나의 장비" 개념이라 슬롯이 하나뿐이다(제단도
    /// 2개가 아니라 무기 종류별로 4개, 2026-08-14 사용자 요청). 좌클릭(기본 공격)과
    /// 우클릭(차지 공격)은 서로 다른 무기가 아니라 이 하나의 무기가 갖는 두 가지
    /// 공격 방식일 뿐이다.</summary>
    public string? EquippedWeaponId { get; private set; }

    /// <summary>콤보 스킬(fire_tornado/fire_aura/fire_laser)이 여전히 원소 조합으로
    /// SheetMusicLibrary를 조회해 발동하므로(SkillCaster.TriggerSkill, 코드는 그대로
    /// 유지) 원소 데이터 자체는 계속 로드해둔다 — 다만 로드아웃(왼손/오른손 배정)은
    /// 더 이상 없고, 무기 시스템과는 별개로 콤보 발동은 이번 작업 범위에서 비활성화
    /// 상태다(PlayerCombat.OnMeasureTail 참고).</summary>
    public IReadOnlyDictionary<string, ElementDefinition> Elements => _elements;
    private readonly Dictionary<string, ElementDefinition> _elements = new();

    public IReadOnlyDictionary<string, WeaponDefinition> Weapons => _weapons;
    private readonly Dictionary<string, WeaponDefinition> _weapons = new();

    [Signal]
    public delegate void StateChangedEventHandler(GameFlowState newState);

    [Signal]
    public delegate void EquippedWeaponChangedEventHandler(string weaponId);

    public override void _Ready()
    {
        LoadElements();
        LoadWeapons();

        // 로비 제단에서 아무것도 고르지 않은 채로 테스트할 때를 위한 기본값.
        // 제단 앞에서 클릭하면 Altar.cs가 이 값을 덮어씀.
        SetEquippedWeapon("shotgun");
    }

    private void LoadElements()
    {
        foreach (var path in ElementResourcePaths)
        {
            var resource = GD.Load<ElementResource>(path);
            if (resource is null)
            {
                GD.PushError($"원소 리소스를 찾을 수 없습니다: {path}");
                continue;
            }
            var def = resource.ToCore();
            _elements[def.Id] = def;
        }
    }

    private void LoadWeapons()
    {
        foreach (var path in WeaponResourcePaths)
        {
            var resource = GD.Load<WeaponResource>(path);
            if (resource is null)
            {
                GD.PushError($"무기 리소스를 찾을 수 없습니다: {path}");
                continue;
            }
            var def = resource.ToCore();
            _weapons[def.Id] = def;
        }
    }

    /// <summary>제단에서 무기를 장착(교체)한다. 원소 로드아웃과 달리 "해제" 개념이
    /// 없다 — 장비는 항상 하나 장착돼 있어야 하므로, 다른 제단에 가서 장착하면 그냥
    /// 바뀐다.</summary>
    public void SetEquippedWeapon(string weaponId)
    {
        EquippedWeaponId = weaponId;
        EmitSignal(SignalName.EquippedWeaponChanged, weaponId);
    }

    public bool TryGetElement(string? elementId, out ElementDefinition element)
    {
        if (elementId is not null && _elements.TryGetValue(elementId, out var found))
        {
            element = found;
            return true;
        }
        element = default!;
        return false;
    }

    public bool TryGetWeapon(string? weaponId, out WeaponDefinition weapon)
    {
        if (weaponId is not null && _weapons.TryGetValue(weaponId, out var found))
        {
            weapon = found;
            return true;
        }
        weapon = default!;
        return false;
    }

    /// <summary>
    /// 현재 장착 무기의 실효 BPM — 무기마다 리듬 템포가 다르므로(2026-08-14 사용자
    /// 요청) 장착 무기를 그대로 반영한다. 로비(무기 미리보기)와 전투(실제 판정)가
    /// 같은 규칙을 공유하도록 여기 한 곳에 둠. 예전엔 왼손/오른손 원소 평균이었지만
    /// (ConductorCore.AverageBpm) 이제 무기가 하나뿐이라 평균을 낼 대상이 없다.
    /// </summary>
    public double ComputeEffectiveBpm(double fallbackBpm) =>
        TryGetWeapon(EquippedWeaponId, out var weapon) ? weapon.Bpm : fallbackBpm;

    public void TransitionTo(GameFlowState state)
    {
        CurrentState = state;
        EmitSignal(SignalName.StateChanged, (int)state);
    }
}
