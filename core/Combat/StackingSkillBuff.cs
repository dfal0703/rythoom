namespace Rythoom.Core.Combat;

/// <summary>
/// 재발동하면 지속시간이 갱신되고, 최대 단계(maxTier)가 2 이상이면 단계도 함께 오르는
/// 스킬 버프(예: 산탄총 "산탄 강화"). maxTier가 1이면 단계는 오르지 않고 지속시간만
/// 갱신되는 단일 갱신형이다. 최대 단계는 Trigger마다 넘기므로 스킬 강화처럼 판 도중
/// 바뀌는 값을 그대로 반영한다. Godot에 의존하지 않는다 — 실제 시간 소스는 Adapter가
/// 매 호출마다 nowSeconds로 주입한다(자체 타이머 없음).
/// </summary>
public sealed class StackingSkillBuff
{
    private readonly double _durationSeconds;
    private double _expireAtSeconds = double.NegativeInfinity;

    public StackingSkillBuff(double durationSeconds)
    {
        _durationSeconds = durationSeconds;
    }

    /// <summary>지금(nowSeconds) 기준으로 버프가 아직 유효한지.</summary>
    public bool IsActive(double nowSeconds) => nowSeconds < _expireAtSeconds;

    /// <summary>재발동 — 아직 활성 중이면 단계를 1 올리고(maxTier에서 멈춤), 만료된
    /// 뒤였다면 1단계로 새로 시작한다. 활성 중에 maxTier가 줄어들었다면 단계도 그
    /// 값으로 내려간다. 어느 쪽이든 지속시간을 nowSeconds 기준으로 다시
    /// durationSeconds만큼 갱신한다.</summary>
    public void Trigger(double nowSeconds, int maxTier)
    {
        int cap = System.Math.Max(maxTier, 1);
        Tier = IsActive(nowSeconds) ? System.Math.Min(Tier + 1, cap) : 1;
        _expireAtSeconds = nowSeconds + _durationSeconds;
    }

    /// <summary>마지막으로 Trigger됐을 때의 단계(만료 여부와 무관하게 남아있는 값) —
    /// 만료 후에도 남아있는 값이라 직접 쓰지 말고 CurrentTier(nowSeconds)를 쓸 것.</summary>
    public int Tier { get; private set; }

    /// <summary>지금(nowSeconds) 기준으로 실제 적용해야 할 단계 — 만료됐으면 0(비활성).</summary>
    public int CurrentTier(double nowSeconds) => IsActive(nowSeconds) ? Tier : 0;

    /// <summary>지금(nowSeconds) 기준 남은 지속시간 비율(0~1) — 버프 바 UI가 그대로
    /// 채움 폭으로 쓴다. 만료됐으면 0.</summary>
    public double RemainingRatio(double nowSeconds)
    {
        double remaining = _expireAtSeconds - nowSeconds;
        return remaining <= 0.0 ? 0.0 : System.Math.Clamp(remaining / _durationSeconds, 0.0, 1.0);
    }
}
