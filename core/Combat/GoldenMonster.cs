namespace Rythoom.Core.Combat;

/// <summary>
/// 황금 몬스터 — 아주 드물게 나타나 플레이어에게서 천천히 멀어지고, 잡으면 경험치를 많이 준다. 스포너가 일반
/// 몬스터를 낳을 때마다 SpawnChance로 이걸 대신 낳고(동시에 하나만), 잡지 못하면 LifetimeSeconds 뒤 사라진다.
/// 수치(체력·속도·경험치)는 resources/enemies/golden.tres에 있다. Godot에 의존하지 않는다.
/// </summary>
public static class GoldenMonster
{
    public const string Id = "golden";

    /// <summary>일반 몬스터 한 마리를 낳는 시도마다 황금 몬스터가 나올 확률.</summary>
    public const double SpawnChance = 0.012;

    /// <summary>나타난 뒤 이 시간(초) 안에 못 잡으면 사라진다.</summary>
    public const double LifetimeSeconds = 45.0;
}
