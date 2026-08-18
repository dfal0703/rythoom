namespace Rythoom.Adapter.Interaction;

/// <summary>
/// "상호작용 키"(F, 사용자 지정 용어)로 상호작용할 수 있는 오브젝트의 공통
/// 인터페이스(2026-08-18 사용자 요청) — 로비 무기 제단(Altar), 포탈(Entrance),
/// 보스 소환 제단(BlackAltar)이 전부 이걸 구현해서 하나의 프롬프트 UI
/// (adapter/UI/InteractionPrompt.cs)와 하나의 감지 로직
/// (adapter/Player/PlayerInteraction.cs)을 공유한다. IDamageable/IContactDamageSource와
/// 같은 패턴 — Player 쪽 코드는 구체 타입을 몰라도 된다.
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

    void Interact();
}
