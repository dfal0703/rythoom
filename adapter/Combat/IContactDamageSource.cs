namespace Rythoom.Adapter.Combat;

/// <summary>플레이어와 몸으로 부딪혔을 때 얼마나 데미지를 주는지. PlayerHurtZone은
/// "monster" 그룹 안에서 이 인터페이스를 구현한 대상만 실제 접촉 데미지 값을
/// 읽는다 — IDamageable과 같은 패턴으로, 몬스터 종류마다 값이 달라도 PlayerHurtZone
/// 쪽 코드는 그대로 재사용된다.</summary>
public interface IContactDamageSource
{
    double ContactDamage { get; }
}
