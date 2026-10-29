using Godot;

namespace Rythoom.Adapter.Interaction;

/// <summary>
/// "상호작용 키"(F)로 상호작용할 수 있는 오브젝트의 공통 인터페이스 — 로비 무기
/// 제단(Altar), 포탈(Entrance), 보스 소환 제단(BlackAltar)이 전부 이걸 구현해서
/// 하나의 프롬프트 UI(InteractionPrompt)와 하나의 감지 로직(PlayerInteraction)을
/// 공유한다. IDamageable/IContactDamageSource와 같은 패턴 — Player 쪽 코드는 구체
/// 타입을 몰라도 된다.
/// </summary>
public interface IInteractable
{
    /// <summary>안내창 첫 줄에 뜨는 오브젝트 이름.</summary>
    string InteractionName { get; }

    /// <summary>지금 F를 눌러 실제로 Interact()가 실행될 수 있는지 — false면 안내창을
    /// 붉게 점등만 하고 Interact()는 부르지 않는다.</summary>
    bool CanInteract { get; }

    /// <summary>CanInteract가 상태에 따라 바뀌는 오브젝트만 문구를 넣는다(예: 보스
    /// 제단의 "활성화됨"/"비활성화됨") — 항상 상호작용 가능한 오브젝트(무기 제단,
    /// 포탈)는 기본값(null)을 그대로 둬서 안내창에 세 번째 줄이 안 생기게 한다.</summary>
    string? StatusLabel => null;

    /// <summary>조준 판정에 쓰는 기준점이 노드 원점(보통 바닥)에서 얼마나 위에 있는지 — 바닥에 놓인 낮은
    /// 오브젝트를 정면으로 가까이서 볼 때도 조준 각도 안에 들어오게 한다. 기본값은 오프셋 없음.</summary>
    Vector3 InteractionOffset => Vector3.Zero;

    void Interact();
}
