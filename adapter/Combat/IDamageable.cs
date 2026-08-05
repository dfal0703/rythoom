namespace Rythoom.Adapter.Combat;

/// <summary>레이캐스트 히트 판정을 받을 수 있는 대상의 공통 인터페이스.
/// 지금은 SandbagDummy(로비 테스트용)만 구현하고, 나중에 적 시스템이 생기면
/// 적 클래스도 이 인터페이스를 구현하면 PlayerCombat 쪽 코드는 그대로 재사용된다.</summary>
public interface IDamageable
{
    void TakeDamage(double amount, string elementId);
}
