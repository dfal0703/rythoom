namespace Rythoom.Core.Combat;

/// <summary>
/// IDamageable.TakeDamage의 elementId 자리에 실리는 피해 출처. 플레이어의 무기/스킬 공격은 무기 ID
/// ("shotgun" 등)를 싣고, 아이템이 만든 2차 피해는 아래 ID를 싣는다. 아이템의 "공격 시" 효과(독·
/// 흡혈·밀치기)는 무기 공격에만 붙는다 — 2차 피해가 다시 효과를 일으켜 끝없이 이어지는 걸 막는다.
/// </summary>
public static class DamageSources
{
    /// <summary>독 틱 피해.</summary>
    public const string Poison = "poison";

    /// <summary>가시 반사 피해.</summary>
    public const string Thorns = "thorns";

    /// <summary>유도 미사일 폭발 — 무기 공격처럼 치명타와 아이템 "공격 시" 효과가 붙는다.</summary>
    public const string Missile = "missile";

    /// <summary>블랙홀 지속 피해 틱 — 틱이 촘촘해서 데미지 숫자를 띄우지 않고 아이템 효과도 붙지 않는다.</summary>
    public const string BlackHole = "black_hole";

    /// <summary>플레이어의 무기/스킬 공격인지(아이템 2차 피해가 아닌지).</summary>
    public static bool IsWeaponAttack(string? elementId) =>
        elementId != Poison && elementId != Thorns && elementId != BlackHole;

    /// <summary>촘촘히 들어오는 지속 피해라 데미지 숫자를 띄우지 않는 출처인지.</summary>
    public static bool IsSilentTick(string? elementId) => elementId == Poison || elementId == BlackHole;
}
