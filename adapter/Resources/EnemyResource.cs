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
    /// <summary>플레이어와 몸으로 부딪혔을 때 주는 데미지(2026-08-18, "재앙의 군단"
    /// 몬스터가 기존 몬스터의 4배 데미지를 가져야 해서 종류별 값이 됨).</summary>
    [Export] public double ContactDamage { get; set; } = 5.0;
    /// <summary>"재앙의 군단" 전용 연출을 켤지 — 흑백(그레이스케일) 스프라이트
    /// (2026-08-18 사용자 요청) + 검은색 오오라(2026-08-18 재수정: "재앙의 군단은
    /// 검은색 오오라가 발산되게 해줘") 둘 다 이 플래그 하나로 함께 켜진다. 둘 다
    /// 별도 에셋 없이 런타임에 만든다(BuildGrayscaleTexture/SetupAura).</summary>
    [Export] public bool DarkVariant { get; set; } = false;

    public EnemyDefinition ToCore() => new(Id, DisplayName, MaxHealth, MoveSpeed, ContactDamage, DarkVariant);
}
