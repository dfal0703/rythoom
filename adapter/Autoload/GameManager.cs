using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Resources;
using Rythoom.Core.Combat;
using Rythoom.Core.Rhythm;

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
    };

    public GameFlowState CurrentState { get; private set; } = GameFlowState.Title;

    /// <summary>로비에서 선택한 원소 ID. Left/Right 클릭에 각각 매핑됨. 양손에 같은
    /// 원소를 동시에 들 수 없다 — SetLeftElement/SetRightElement가 반대쪽 손과
    /// 겹치면 거부한다.</summary>
    public string? LeftElementId { get; private set; }
    public string? RightElementId { get; private set; }

    public IReadOnlyDictionary<string, ElementDefinition> Elements => _elements;
    private readonly Dictionary<string, ElementDefinition> _elements = new();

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

    /// <summary>제단에서 한쪽 손만 갱신할 때 사용(다른 쪽 손은 유지). 반대쪽 손이 이미
    /// 같은 원소면 거부하고 false를 반환 — 양손에 같은 원소를 동시에 들 수 없다.</summary>
    public bool SetLeftElement(string elementId)
    {
        if (RightElementId == elementId)
            return false;
        LeftElementId = elementId;
        EmitSignal(SignalName.LeftElementChanged, elementId);
        return true;
    }

    /// <summary>반대쪽 손이 이미 같은 원소면 거부하고 false를 반환.</summary>
    public bool SetRightElement(string elementId)
    {
        if (LeftElementId == elementId)
            return false;
        RightElementId = elementId;
        EmitSignal(SignalName.RightElementChanged, elementId);
        return true;
    }

    /// <summary>빈 제단에서 왼손 원소를 해제. 오른손마저 비어있으면(원소를 하나도 안
    /// 남기게 되면) 거부하고 false를 반환 — 최소 한 원소는 항상 장착돼 있어야 한다.</summary>
    public bool ClearLeftElement()
    {
        if (RightElementId is null)
            return false;
        LeftElementId = null;
        EmitSignal(SignalName.LeftElementChanged, "");
        return true;
    }

    /// <summary>빈 제단에서 오른손 원소를 해제. 왼손마저 비어있으면 거부.</summary>
    public bool ClearRightElement()
    {
        if (LeftElementId is null)
            return false;
        RightElementId = null;
        EmitSignal(SignalName.RightElementChanged, "");
        return true;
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

    /// <summary>
    /// 현재 로드아웃 기준 실효 BPM (기획서: 원소 하나면 그 bpm, 둘이면 평균).
    /// 로비(원소 미리보기)와 전투(실제 판정)가 같은 규칙을 공유하도록 여기 한 곳에 둠.
    /// </summary>
    public double ComputeEffectiveBpm(double fallbackBpm)
    {
        bool hasLeft = TryGetElement(LeftElementId, out var left);
        bool hasRight = TryGetElement(RightElementId, out var right);

        if (hasLeft && hasRight)
            return ConductorCore.AverageBpm(left.Bpm, right.Bpm);
        if (hasLeft)
            return left.Bpm;
        if (hasRight)
            return right.Bpm;
        return fallbackBpm;
    }

    public void TransitionTo(GameFlowState state)
    {
        CurrentState = state;
        EmitSignal(SignalName.StateChanged, (int)state);
    }
}
