namespace Rythoom.Core.Items;

/// <summary>상자에서 얻는 아이템 — 각각 새 부가효과를 하나씩 부여한다.</summary>
public enum ItemKind
{
    /// <summary>모든 공격이 독을 건다.</summary>
    Poison,
    /// <summary>공격으로 준 피해의 일부를 체력으로 회복한다.</summary>
    Lifesteal,
    /// <summary>공격에 맞은 몬스터가 뒤로 밀려난다.</summary>
    Knockback,
    /// <summary>일정 시간마다 피해를 막는 보호막이 생긴다.</summary>
    Shield,
    /// <summary>체력이 일정 비율 이하인 몬스터를 즉사시킨다.</summary>
    Execute,
    /// <summary>몬스터에게 접촉 피해를 받으면 그 몬스터에게 피해를 되돌려준다.</summary>
    Thorns,
    /// <summary>죽으면 체력을 일부 되찾고 부활한다 — 단계가 곧 남은 부활 횟수이고, 부활할 때마다 하나씩 줄어든다.</summary>
    Revive,
    /// <summary>공격에 맞은 몬스터의 이동 속도가 잠시 느려진다.</summary>
    Slow,
    /// <summary>일정 시간마다 자동으로 시간이 멈춰 몬스터가 잠시 굳는다.</summary>
    TimeStop,
    /// <summary>일정 시간마다 가까운 몬스터를 쫓아가 터지는 유도 미사일이 나간다.</summary>
    Missile,
    /// <summary>피해를 받으면 잠시 이동 속도가 오른다.</summary>
    HitSpeed,
    /// <summary>피해를 받은 뒤의 무적 시간이 늘어난다.</summary>
    HitInvulnerability,
}
