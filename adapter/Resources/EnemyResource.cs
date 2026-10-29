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
    /// <summary>플레이어와 몸으로 부딪혔을 때 주는 데미지 — 몬스터 종류별로 다른 값을
    /// 가질 수 있다.</summary>
    [Export] public double ContactDamage { get; set; } = 5.0;
    /// <summary>"재앙의 군단" 전용 연출(흑백 스프라이트 + 검은색 오오라)을 켤지 —
    /// 둘 다 별도 에셋 없이 런타임에 만든다(BuildGrayscaleTexture/SetupAura).</summary>
    [Export] public bool DarkVariant { get; set; } = false;
    /// <summary>처치했을 때 플레이어가 얻는 경험치.</summary>
    [Export] public double ExperienceReward { get; set; } = 1.0;
    /// <summary>true면 플레이어를 쫓지 않고 천천히 멀어진다(황금 몬스터).</summary>
    [Export] public bool Flees { get; set; } = false;
    /// <summary>금색 외형(스프라이트 색 + 금빛 오오라)을 켠다.</summary>
    [Export] public bool GoldenVariant { get; set; } = false;

    public EnemyDefinition ToCore() =>
        new(Id, DisplayName, MaxHealth, MoveSpeed, ContactDamage, DarkVariant, ExperienceReward, Flees, GoldenVariant);
}
