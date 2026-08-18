using System;
using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Combat;
using Rythoom.Adapter.Interaction;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 로비 안내 몹 — 포탈 왼쪽에 서 있는 무해한 몬스터(2026-08-18 사용자 요청).
/// SandbagDummy처럼 체력 무한 취급(때릴 수는 있지만 죽지 않음)이고, 아무 행동도
/// 하지 않으며(정지 상태, AI/이동 없음 — CharacterBody3D가 아니라 StaticBody3D)
/// 플레이어에게 데미지를 주지 않는다 — "monster" 그룹에 안 들어가므로
/// PlayerHurtZone의 접촉 데미지 대상도 아니다.
///
/// 때리면(IDamageable.TakeDamage) HitReactionLines 중 하나를 무작위로 머리 위에
/// 띄운다 — 2026-08-18 재수정: "상호작용 대사처럼 뜨게 해줘"에 따라 배경 없는
/// 순수 텍스트(FloatingText, 폐기됨) 대신 대사와 똑같은 말풍선(SpeechBubble)을
/// 쓴다. "때리면 세 문구 중 하나를 출력"이라는 요청은 순서 제약이 없어서 매번
/// 순수 무작위로 뽑는다(대사 쪽과 다름).
///
/// IInteractable로 상호작용하면(F, PlayerInteraction 공용 로직) 말풍선
/// (SpeechBubbleSpawner)으로 DialogueLines 중 하나를 내뱉는다 — 이쪽은 "랜덤
/// 순서대로 출력해. (랜덤 순서가 끝난 이후에는 다시 처음부터 말함.)"이라는 명시적
/// 요청이 있어서, 매번 새로 뽑는 대신 4개를 한 번 섞은 순서를 큐에 담아 하나씩
/// 소비하고, 다 쓰면 다시 섞어서 채운다(TerrainHeightField.BuildConnectivity와
/// 같은 Fisher-Yates 셔플).
/// </summary>
public partial class GuideMonster : StaticBody3D, IDamageable, IInteractable
{
    private static readonly Texture2D GuideTexture = GD.Load<Texture2D>("res://resources/sprite/enemy/goblin_sprite.png");
    /// <summary>적대적인 몬스터(무채색 고블린 스프라이트 원색)와 한눈에 구분되도록
    /// 우호적인 파란빛 톤으로 물들인다.</summary>
    private static readonly Color GuideTint = new(0.45f, 0.75f, 0.95f);

    private static readonly string[] HitReactionLines =
    {
        "난 착한 몬스터야!",
        "때리지마!",
        "아프다고!",
    };

    private static readonly string[] DialogueLines =
    {
        "뒤에 샌드백 보이지? 저걸 시험삼아 때려봐.",
        "포탈 안의 몬스터들은 악독해. 난 아니지만.",
        "왼쪽 위의 악보를 완성시켜 스킬을 사용할 수 있어.",
        "재앙의 군단은 무시무시해. 마주치면 빠르게 스테이지를 탈출해야 해.",
        "높은 지형에는 보스를 소환하는 검은 제단이 있어.",
        "정박(모서리)에 맞춰 공격하면 데미지 배율이 올라가.",
        "모든 악보의 시작 지점은 맨 윗 모서리야. 검은색 테두리로 칠해져 있어.",
    };

    [Export] public NodePath IconPath = "Icon";
    [Export] public float SquashDuration = 0.06f;
    [Export] public float RecoverDuration = 0.24f;
    // 2026-08-18 재수정: "대사창 조금 아래로 내려줘"(1.6 → 1.3) → "좀더 하단으로
    // 내려줘"(1.3 → 1.0).
    [Export] public float SpeechHeight = 1.0f;

    /// <summary>2026-08-18 사용자 요청: "F키 대화와 피격 대사를 쿨타임 1초씩
    /// 둬줘" — 서로 독립된 쿨타임이라 대화 중 연타로 맞아도(또는 그 반대도) 서로
    /// 영향을 안 준다. 대화 쪽은 IInteractable.CanInteract를 쿨타임에 그대로
    /// 물려서, 기존 상호작용 시스템의 "지금 안 됨" 처리(안내창 빨간 점등, F를
    /// 눌러도 Interact() 자체가 안 불림)를 그대로 재사용한다 — 별도 무시 로직이
    /// 필요 없다. 피격 쪽은 그런 UI 피드백 체계가 없어서 조용히 대사만 건너뛴다
    /// (스쿼시 애니메이션은 매 타격마다 그대로 재생 — 맞았다는 느낌 자체는 계속
    /// 줘야 하므로 대사 쿨타임과 분리).</summary>
    [Export] public float InteractCooldownSeconds = 1.0f;
    [Export] public float HitReactionCooldownSeconds = 1.0f;

    private HitSquashEffect _hitSquash = null!;
    private readonly List<string> _dialogueQueue = new();
    private float _interactCooldownTimer;
    private float _hitReactionCooldownTimer;

    public string InteractionName => "가이드";
    public bool CanInteract => _interactCooldownTimer <= 0f;

    public override void _Ready()
    {
        AddToGroup("damageable");
        AddToGroup("interactable");
        SetupIcon();
        _hitSquash = new HitSquashEffect(this, SquashDuration, RecoverDuration);
    }

    public override void _Process(double delta)
    {
        if (_interactCooldownTimer > 0f)
            _interactCooldownTimer -= (float)delta;
        if (_hitReactionCooldownTimer > 0f)
            _hitReactionCooldownTimer -= (float)delta;
    }

    private void SetupIcon()
    {
        if (!HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
            return;
        SpriteBillboard.ApplyTo(icon, GuideTexture, GuideTint);
    }

    public void TakeDamage(double amount, string elementId)
    {
        _hitSquash.Play();

        if (_hitReactionCooldownTimer > 0f)
            return;
        _hitReactionCooldownTimer = HitReactionCooldownSeconds;

        string line = HitReactionLines[Random.Shared.Next(HitReactionLines.Length)];
        GD.Print($"[GuideMonster] {line}");
        SpeechBubbleSpawner.Spawn(this, GlobalPosition + Vector3.Up * SpeechHeight, line);
    }

    public void Interact()
    {
        _interactCooldownTimer = InteractCooldownSeconds;
        SpeechBubbleSpawner.Spawn(this, GlobalPosition + Vector3.Up * SpeechHeight, NextDialogueLine());
    }

    private string NextDialogueLine()
    {
        if (_dialogueQueue.Count == 0)
            RefillShuffledDialogueQueue();

        string line = _dialogueQueue[^1];
        _dialogueQueue.RemoveAt(_dialogueQueue.Count - 1);
        return line;
    }

    /// <summary>Fisher-Yates로 섞어 큐에 채운다 — 리스트 끝에서부터 뽑아 쓰므로
    /// (NextDialogueLine의 RemoveAt(마지막)) 소비가 O(1)이다.</summary>
    private void RefillShuffledDialogueQueue()
    {
        _dialogueQueue.AddRange(DialogueLines);
        for (int i = _dialogueQueue.Count - 1; i > 0; i--)
        {
            int j = Random.Shared.Next(i + 1);
            (_dialogueQueue[i], _dialogueQueue[j]) = (_dialogueQueue[j], _dialogueQueue[i]);
        }
    }
}
