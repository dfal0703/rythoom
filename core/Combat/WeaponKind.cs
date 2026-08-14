namespace Rythoom.Core.Combat;

/// <summary>제안서 기준 4종 무기. 실질 구현은 Shotgun부터(2026-08-14) — 나머지는
/// WeaponDefinition/SkillCaster에 틀만 마련해두고 TODO로 남겨둔다.</summary>
public enum WeaponKind
{
    Shotgun,
    Laser,
    Sniper,
    Melee,
}
