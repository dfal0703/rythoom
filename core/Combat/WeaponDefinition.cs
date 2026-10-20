namespace Rythoom.Core.Combat;

/// <summary>
/// 무기 하나의 순수 데이터 — Godot Resource에 의존하지 않는다(Adapter의
/// WeaponResource가 .tres ↔ 이 타입 변환을 맡음). 로드아웃은 장착된 무기 1개
/// (GameManager.EquippedWeaponId)이고, 무기마다 리듬 템포(Bpm)가 다르다 — 제단에서
/// 무기를 바꾸면 GameManager.ComputeEffectiveBpm이 Conductor에 반영한다.
///
/// PelletCount/SpreadDegrees는 산탄총(Shotgun)에서만 쓰인다 — 다른 종류는 구현
/// 전까지 스캐폴딩 기본값(1/0)만 채워둔다. ChargeDamageMultiplier/
/// ChargePelletCountMultiplier는 우클릭 차지 공격(롱노트)에 적용하는 배율.
///
/// MaxAmmo/ReloadSeconds도 산탄총에서만 쓴다. MaxAmmo가 0이면 그 무기는 탄약
/// 시스템을 안 쓴다는 뜻(SkillCaster가 Kind==Shotgun일 때만 AmmoMagazine을 소비).
///
/// MusicTrackId는 resources/music/{id}.tres의 곡 — 비어 있으면 이 무기는 씬에 붙은
/// 기본 MusicPlayer(Godot 오디오)로 재생한다.</summary>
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
    string TraitDescription,
    string MusicTrackId = ""
);
