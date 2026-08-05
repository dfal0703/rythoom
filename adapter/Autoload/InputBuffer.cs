using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Lobby;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// 좌/우클릭 입력을 감지해 "최근 원소 시퀀스"를 유지하는 Autoload.
/// 클릭 -> 원소 ID 매핑은 GameManager의 로드아웃을 참조하고, 조합 판정은
/// Core.Combat.ComboResolver에 위임한다. 이 클래스는 Godot 입력 이벤트를
/// 순수 데이터로 변환해 Core에 넘기는 Adapter 역할만 한다.
/// </summary>
public partial class InputBuffer : Node
{
    [Export] public int MaxSequenceLength = 8;

    private readonly List<string> _recentElements = new();
    private ComboResolver? _resolver;
    private IAltar? _activeAltar;

    [Signal]
    public delegate void ElementInputEventHandler(string elementId);

    [Signal]
    public delegate void ComboResolvedEventHandler(string skillId);

    public void Configure(ComboResolver resolver)
    {
        _resolver = resolver;
    }

    /// <summary>Altar.cs가 플레이어 진입/이탈 시 호출. 활성 제단이 있으면 클릭이
    /// 전투 콤보 대신 원소 할당으로 라우팅된다.</summary>
    public void SetActiveAltar(IAltar altar) => _activeAltar = altar;

    public void ClearActiveAltar(IAltar altar)
    {
        if (ReferenceEquals(_activeAltar, altar))
            _activeAltar = null;
    }

    public override void _Ready()
    {
        // 선언 순서상 GameManager가 먼저 준비되므로 여기서 안전하게 가져올 수 있음
        // (project.godot [autoload] 순서: Conductor, GameManager, InputBuffer).
        var gameManager = GetNode<GameManager>("/root/GameManager");
        Configure(gameManager.GetComboResolver());
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton { Pressed: true } mb)
            return;

        var click = mb.ButtonIndex switch
        {
            MouseButton.Left => ClickInput.Left,
            MouseButton.Right => ClickInput.Right,
            _ => (ClickInput?)null,
        };
        if (click is null)
            return;

        if (_activeAltar is not null)
        {
            _activeAltar.AssignElement(click.Value);
            return;
        }

        var gameManager = GetNode<GameManager>("/root/GameManager");
        string? elementId = click == ClickInput.Left
            ? gameManager.LeftElementId
            : gameManager.RightElementId;
        if (elementId is null)
            return;

        RecordElement(elementId);
    }

    private void RecordElement(string elementId)
    {
        _recentElements.Add(elementId);
        if (_recentElements.Count > MaxSequenceLength)
            _recentElements.RemoveAt(0);

        EmitSignal(SignalName.ElementInput, elementId);

        var combo = _resolver?.TryResolve(_recentElements);
        if (combo is not null)
            EmitSignal(SignalName.ComboResolved, combo.SkillId);
    }
}
