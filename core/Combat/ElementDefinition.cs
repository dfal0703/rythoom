namespace Rythoom.Core.Combat;

/// <summary>
/// 원소 하나의 순수 데이터. Godot Resource가 아님 — 에디터에서 데이터를 만질 땐
/// adapter/Resources/ElementResource.cs (Resource 래퍼)를 통해 이 타입으로 변환해서 쓴다.
/// </summary>
public sealed record ElementDefinition(
    string Id,
    string DisplayName,
    double Bpm,
    double BaseDamage,
    bool HasHealOnHit,
    bool RequiresCombination,
    string TraitDescription
);
