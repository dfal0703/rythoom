namespace Rythoom.Core.Combat;

/// <summary>
/// 적 하나의 순수 데이터. Godot Resource가 아님 — 에디터에서 데이터를 만질 땐
/// adapter/Resources/EnemyResource.cs(Resource 래퍼)를 통해 이 타입으로 변환해서 쓴다.
/// ElementDefinition과 같은 패턴.
///
/// ContactDamage/DarkVariant는 2026-08-18 "재앙의 군단" 몬스터 추가(사용자 요청)로
/// 생겼다 — 예전엔 몸 부딪힘 데미지가 PlayerHurtZone에 고정값 하나뿐이었는데, 몬스터
/// 종류마다 다른 접촉 데미지가 필요해져서 데이터로 뺐다(Enemy.ContactDamage,
/// IContactDamageSource 참고). DarkVariant는 원래 "흑백 스프라이트" 하나만 표시하는
/// 플래그(GrayscaleSprite)였는데, "검은색 오오라"도 같은 재앙의 군단 전용 연출이라
/// 이름을 더 넓은 의미로 바꿨다 — 흑백 텍스처(Enemy.BuildGrayscaleTexture)와 검은
/// 오오라(Enemy.SetupAura) 둘 다 이 플래그 하나로 함께 켜진다.
/// </summary>
public sealed record EnemyDefinition(
    string Id,
    string DisplayName,
    double MaxHealth,
    double MoveSpeed,
    double ContactDamage,
    bool DarkVariant
);
