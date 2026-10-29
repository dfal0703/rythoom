namespace Rythoom.Core.Combat;

/// <summary>
/// 적 하나의 순수 데이터. Godot Resource가 아님 — 에디터에서 데이터를 만질 땐
/// adapter/Resources/EnemyResource.cs(Resource 래퍼)를 통해 이 타입으로 변환해서 쓴다.
/// ElementDefinition과 같은 패턴.
///
/// ContactDamage는 몬스터 종류마다 다른 몸 부딪힘 데미지를 지정한다(Enemy.ContactDamage,
/// IContactDamageSource 참고). DarkVariant는 흑백 텍스처(Enemy.BuildGrayscaleTexture)와
/// 검은 오오라(Enemy.SetupAura) 연출을 함께 켜는 플래그다. ExperienceReward는 처치했을 때
/// 플레이어가 얻는 경험치다. Flees가 true면 플레이어를 쫓지 않고 천천히 멀어지며(황금 몬스터),
/// GoldenVariant는 금색 외형(Enemy.SetupIcon/SetupAura)을 켠다.
/// </summary>
public sealed record EnemyDefinition(
    string Id,
    string DisplayName,
    double MaxHealth,
    double MoveSpeed,
    double ContactDamage,
    bool DarkVariant,
    double ExperienceReward = 1.0,
    bool Flees = false,
    bool GoldenVariant = false
);
