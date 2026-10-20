using Godot;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Resources;

/// <summary>
/// Core.Combat.WeaponDefinition의 Godot Resource 래퍼. ElementResource와 같은 자리 —
/// 기획자가 에디터에서 .tres 에셋으로 무기 수치를 편집할 수 있게 해준다(Core는 이
/// 클래스의 존재를 모른다, ToCore()로 순수 데이터로 변환해서 넘겨줌).
/// </summary>
[GlobalClass]
public partial class WeaponResource : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
    [Export] public WeaponKind Kind { get; set; } = WeaponKind.Shotgun;
    [Export] public double Bpm { get; set; } = 60.0;
    [Export] public double BaseDamage { get; set; } = 10.0;
    [Export] public int PelletCount { get; set; } = 1;
    [Export] public double SpreadDegrees { get; set; } = 0.0;
    [Export] public double ChargeDamageMultiplier { get; set; } = 1.5;
    [Export] public double ChargePelletCountMultiplier { get; set; } = 1.5;
    /// <summary>0이면 이 무기는 탄약 시스템을 안 씀 — 지금은 산탄총만 실제로 쓴다.</summary>
    [Export] public int MaxAmmo { get; set; } = 0;
    [Export] public double ReloadSeconds { get; set; } = 0.0;
    [Export(PropertyHint.MultilineText)] public string TraitDescription { get; set; } = "";
    /// <summary>resources/music/{id}.tres의 곡 ID. 비우면 씬 기본 음악을 쓴다.</summary>
    [Export] public string MusicTrackId { get; set; } = "";

    public WeaponDefinition ToCore() => new(
        Id, DisplayName, Kind, Bpm, BaseDamage, PelletCount, SpreadDegrees,
        ChargeDamageMultiplier, ChargePelletCountMultiplier, MaxAmmo, ReloadSeconds, TraitDescription,
        MusicTrackId);
}
