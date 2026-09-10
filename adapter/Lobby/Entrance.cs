using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Interaction;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 입구(포탈). 조준선을 대고 상호작용 키(F)를 누르면 다음 씬(현재는 battlemap1)으로
/// 전환한다 — 로비 무기 제단·보스 소환 제단과 같은 IInteractable 방식(조준 + F).
/// NoticeCenter는 Autoload라 씬 전환에도 죽지 않으므로, 여기서 Push한 뒤 바로
/// ChangeSceneToFile을 불러도 알림이 끊기지 않고 배틀맵 로드 후까지 이어서 보인다.
/// </summary>
public partial class Entrance : Area3D, IInteractable
{
    [Export] public string NextScenePath = "res://scenes/battlemap1.tscn";

    public string InteractionName => "포탈";
    public bool CanInteract => true;

    public override void _Ready()
    {
        AddToGroup("interactable");
    }

    public void Interact()
    {
        GD.Print($"[Entrance] 입장 -> {NextScenePath}");
        GetNode<NoticeCenter>("/root/NoticeCenter").Push("퀘스트 갱신됨", NoticeCenter.QuestCompleteColor);
        GetTree().ChangeSceneToFile(NextScenePath);
    }
}
