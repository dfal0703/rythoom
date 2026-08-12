using Godot;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Resources;

/// <summary>
/// Core.Combat.EnemyDefinition의 Godot Resource 래퍼. 기획자가 에디터에서 .tres
/// 에셋으로 적 수치를 편집할 수 있게 해주는 Adapter 계층 — ElementResource와 같은
/// 패턴. Core는 이 클래스의 존재를 모른다(ToCore()로 순수 데이터로 변환해서 넘김).
/// </summary>
[GlobalClass]
public partial class EnemyResource : Resource
{
    [Export] public string Id { get; set; } = "";
    [Export] public string DisplayName { get; set; } = "";
    [Export] public double MaxHealth { get; set; } = 30.0;
    [Export] public double MoveSpeed { get; set; } = 2.0;

    public EnemyDefinition ToCore() => new(Id, DisplayName, MaxHealth, MoveSpeed);
}
