using Godot;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Resources;

/// <summary>
/// Core.Combat.ElementDefinition의 Godot Resource 래퍼. 기획자가 에디터에서
/// .tres 에셋으로 원소 수치를 편집할 수 있게 해주는 Adapter 계층 — Core는 이
/// 클래스의 존재를 모른다 (ToCore()로 순수 데이터로 변환해서 넘겨줌).
/// </summary>
[GlobalClass]
public partial class ElementResource : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
    [Export] public double Bpm { get; set; } = 60.0;
    [Export] public double BaseDamage { get; set; } = 10.0;
    [Export] public bool HasHealOnHit { get; set; }
    [Export] public bool RequiresCombination { get; set; }
    [Export(PropertyHint.MultilineText)] public string TraitDescription { get; set; } = "";

    public ElementDefinition ToCore() => new(
        Id, DisplayName, Bpm, BaseDamage, HasHealOnHit, RequiresCombination, TraitDescription);
}
