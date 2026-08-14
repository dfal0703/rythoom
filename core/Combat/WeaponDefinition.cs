namespace Rythoom.Core.Combat;

/// <summary>
/// 무기 하나의 순수 데이터. ElementDefinition과 같은 자리 — Godot Resource에 의존하지
/// 않는다(Adapter의 WeaponResource가 .tres <-> 이 타입 변환을 맡음). 이제 로드아웃은
/// 왼손/오른손 원소 2개가 아니라 장착된 무기 1개(GameManager.EquippedWeaponId)이고,
/// 무기마다 리듬 템포(Bpm)가 다르다(2026-08-14 사용자 요청) — 제단에서 무기를 바꾸면
/// GameManager.ComputeEffectiveBpm이 이 값을 그대로 Conductor에 반영한다.
///
/// PelletCount/SpreadDegrees는 현재 산탄총(Shotgun)에서만 실제로 쓰인다 — 다른 종류는
/// 실질 구현 전까지 스캐폴딩 기본값(1/0)만 채워둔다(SkillCaster.FireBasicAttack의 Kind별
/// switch 참고). ChargeDamageMultiplier/ChargePelletCountMultiplier는 우클릭 차지
/// 공격(롱노트)에 적용하는 배율 — DamageCalculator와 같은 "실제 밸런스는 추후 기획
/// 확정 후 채움" 스켈레톤 방침이다.
///
/// MaxAmmo/ReloadSeconds도 지금은 산탄총에서만 쓴다(2026-08-14 사용자 요청: "산탄총에서만
/// 특수 UI" — 잔탄 10발, 소진/R키로 재장전). MaxAmmo가 0이면 그 무기는 탄약 시스템을
/// 안 쓴다는 뜻(SkillCaster가 Kind==Shotgun일 때만 AmmoMagazine을 실제로 소비한다).</summary>
public sealed record WeaponDefinition(
    string Id,
    string DisplayName,
    WeaponKind Kind,
    double Bpm,
    double BaseDamage,
    int PelletCount,
    double SpreadDegrees,
    double ChargeDamageMultiplier,
    double ChargePelletCountMultiplier,
    int MaxAmmo,
    double ReloadSeconds,
    string TraitDescription
);
