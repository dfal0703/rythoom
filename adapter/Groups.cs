namespace Rythoom.Adapter;

/// <summary>
/// 노드 그룹 이름 — 여러 스크립트가 같은 그룹을 부르므로 문자열 리터럴을 흩어 두지 않고 여기 한 곳에서 정한다.
/// 그룹에 들어가는 쪽(AddToGroup)과 찾는 쪽(GetNodesInGroup/IsInGroup)이 같은 상수를 쓰면 오타로 서로 못 만나는
/// 일이 없다.
/// </summary>
public static class Groups
{
    /// <summary>플레이어 몸(CharacterBody3D) 하나.</summary>
    public const string Player = "player";

    /// <summary>살아 있는 몬스터(Enemy) 전부 — 어느 스포너가 낳았든 공유한다.</summary>
    public const string Monster = "monster";

    /// <summary>투사체·폭발이 맞힐 수 있는 대상(IDamageable).</summary>
    public const string Damageable = "damageable";

    /// <summary>조준하고 F로 상호작용할 수 있는 오브젝트(IInteractable).</summary>
    public const string Interactable = "interactable";

    /// <summary>맵에 흩어진 오브젝트 — 남은 개수 HUD(MapObjectCountHud)가 센다.</summary>
    public const string StatAltar = "stat_altar";
    public const string TreasureChest = "treasure_chest";
    public const string HealingSpring = "healing_spring";
    public const string PoisonBush = "poison_bush";

    public const string ExperienceOrb = "experience_orb";

    /// <summary>황금 몬스터 — 스포너가 동시에 하나만 낳게 확인하는 데 쓴다.</summary>
    public const string GoldenMonster = "golden_monster";

    public const string ItemAbilityRunner = "item_ability_runner";
}
