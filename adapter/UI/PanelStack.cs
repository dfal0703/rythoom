using System.Collections.Generic;
using Godot;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 경량 패널 스택 매니저. Haare의 SceneUIManager(Addressable 연동 패널 스택)를
/// 대체하는 최소 버전 — 이 게임은 로비/전투 HUD 두어 개 수준이라 Addressable급
/// 비동기 로딩 시스템은 불필요, PackedScene을 직접 인스턴스화한다.
/// 씬 트리에 Control 컨테이너 노드로 배치해서 사용.
/// </summary>
public partial class PanelStack : Control
{
    private readonly Stack<Control> _stack = new();

    public Control Push(PackedScene panelScene)
    {
        var instance = panelScene.Instantiate<Control>();
        AddChild(instance);
        if (_stack.Count > 0)
            _stack.Peek().Visible = false;
        _stack.Push(instance);
        return instance;
    }

    public void Pop()
    {
        if (_stack.Count == 0)
            return;
        var top = _stack.Pop();
        top.QueueFree();
        if (_stack.Count > 0)
            _stack.Peek().Visible = true;
    }
}
