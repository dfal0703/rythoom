namespace Rythoom.Adapter.Combat;

/// <summary>레이캐스트 히트 판정을 받을 수 있는 대상의 공통 인터페이스.
/// SandbagDummy(로비 테스트용)와 Enemy(전투용)가 구현한다.</summary>
public interface IDamageable
{
    void TakeDamage(double amount, string elementId);
}
