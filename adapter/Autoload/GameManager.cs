using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Resources;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Autoload;

public enum GameFlowState
{
    Title,
    Lobby,
    Combat,
    WaveClear,
}

/// <summary>
/// 전역 게임 흐름 상태 보관용 Autoload. 실제 상태 "전이" 규칙은 Godot State Charts
/// 애드온(addons/godot_state_charts)으로 별도 구성 예정 — 이 클래스는 현재 상태,
/// 원소 데이터(.tres) 로딩, 로비에서 고른 원소 2종 같은 세션 데이터를 들고 있는 저장소 역할.
/// </summary>
public partial class GameManager : Node
{
    private static readonly string[] ElementResourcePaths =
    {
        "res://resources/elements/fire.tres",
        "res://resources/elements/holy.tres",
        "res://resources/elements/wind.tres",
        "res://resources/elements/earth.tres",
        "res://resources/elements/electric.tres",
    };

    public GameFlowState CurrentState { get; private set; } = GameFlowState.Title;

    /// <summary>로비에서 선택한 원소 ID. Left/Right 클릭에 각각 매핑됨.</summary>
    public string? LeftElementId { get; private set; }
    public string? RightElementId { get; private set; }

    public IReadOnlyDictionary<string, ElementDefinition> Elements => _elements;
    private readonly Dictionary<string, ElementDefinition> _elements = new();
    private ComboResolver? _comboResolver;

    [Signal]
    public delegate void StateChangedEventHandler(GameFlowState newState);

    [Signal]
    public delegate void LeftElementChangedEventHandler(string elementId);

    [Signal]
    public delegate void RightElementChangedEventHandler(string elementId);

    public override void _Ready()
    {
        LoadElements();

        // 로비 제단에서 아무것도 고르지 않은 채로 테스트할 때를 위한 기본값.
        // 제단 앞에서 좌/우클릭하면 Altar.cs가 이 값을 덮어씀.
        SetLoadout("fire", "wind");
    }

    private void LoadElements()
    {
        foreach (var path in ElementResourcePaths)
        {
            var resource = GD.Load<ElementResource>(path);
            if (resource is null)
            {
                GD.PushError($"원소 리소스를 찾을 수 없습니다: {path}");
                continue;
            }
            var def = resource.ToCore();
            _elements[def.Id] = def;
        }
    }

    public void SetLoadout(string leftElementId, string rightElementId)
    {
        SetLeftElement(leftElementId);
        SetRightElement(rightElementId);
    }

    /// <summary>제단에서 한쪽 손만 갱신할 때 사용 (다른 쪽 손은 유지).</summary>
    public void SetLeftElement(string elementId)
    {
        LeftElementId = elementId;
        EmitSignal(SignalName.LeftElementChanged, elementId);
    }

    public void SetRightElement(string elementId)
    {
        RightElementId = elementId;
        EmitSignal(SignalName.RightElementChanged, elementId);
    }

    public bool TryGetElement(string? elementId, out ElementDefinition element)
    {
        if (elementId is not null && _elements.TryGetValue(elementId, out var found))
        {
            element = found;
            return true;
        }
        element = default!;
        return false;
    }

    public void TransitionTo(GameFlowState state)
    {
        CurrentState = state;
        EmitSignal(SignalName.StateChanged, (int)state);
    }

    /// <summary>
    /// 콤보 판정기를 지연 생성해서 반환 (InputBuffer가 자신의 _Ready에서 가져감).
    /// 샘플 콤보 하나만 등록 — 기획서 예시(불-바람-바람-불 -> 화염 토네이도).
    /// 실제 콤보 밸런싱 표는 추후 기획 확정 후 여기에 추가.
    /// </summary>
    public ComboResolver GetComboResolver()
    {
        return _comboResolver ??= new ComboResolver(new[]
        {
            new ComboDefinition("fire_tornado", new[] { "fire", "wind", "wind", "fire" }),
        });
    }
}
