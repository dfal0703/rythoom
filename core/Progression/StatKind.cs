namespace Rythoom.Core.Progression;

/// <summary>스탯 제단에서 올릴 수 있는 캐릭터 기본 스탯.</summary>
public enum StatKind
{
    MoveSpeed,
    MaxHealth,
    HealthRegen,
    Defense,
    ExperienceGain,
    PickupRange,
    /// <summary>받는 피해를 확률로 완전히 피한다.</summary>
    Dodge,
    /// <summary>무기 공격이 치명타가 될 확률.</summary>
    CritChance,
    /// <summary>치명타일 때 피해 배율의 증가분.</summary>
    CritDamage,
}
