namespace Rythoom.Core.Combat;

/// <summary>
/// 숲 맵의 독가시 덤불 수치 — 플레이어가 덤불 범위에 닿아 있는 동안 중독이 걸려(초당 DamagePerSecond, 닿을 때마다
/// DurationSeconds로 갱신) 범위를 벗어난 뒤에도 잠시 이어진다. 독 피해는 TickSeconds마다 들어오고 보호막과 회피를
/// 무시한다. Godot에 의존하지 않는다.
/// </summary>
public static class PoisonBush
{
    public const double DamagePerSecond = 4.0;
    public const double DurationSeconds = 4.0;
    public const double TickSeconds = 0.5;
}
