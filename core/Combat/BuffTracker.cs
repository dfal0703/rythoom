using System.Collections.Generic;

namespace Rythoom.Core.Combat;

/// <summary>버프 바 UI가 그릴 활성 버프 하나의 스냅샷 — 어떤 버프인지(Id), 아이콘에
/// 보여줄 텍스트(Label — 예: "S1", "난사"), 지속시간이 얼마나 남았는지
/// (RemainingRatio, 0~1) 순수 데이터만 담는다. Tier는 판정/데미지 계산 쪽(예:
/// DamageCalculator.ShotgunBoostMultiplier)에서 여전히 쓰므로 같이 들고 있다.</summary>
public readonly record struct BuffDisplay(string Id, string Label, int Tier, double RemainingRatio);

/// <summary>
/// 여러 개의 중첩형 스킬 버프(StackingSkillBuff)를 id로 관리한다. 처음 보는 id로
/// Trigger하면 슬롯이 하나 새로 생기고, 이미 있는 id면 그 버프의 단계만 올라간다.
///
/// ActiveBuffs()는 매 프레임 지금 살아있는 버프만 등록 순서대로 반환한다 — 만료된
/// 버프는 자동으로 목록에서 빠진다(CurrentTier가 0이면 걸러냄). 슬롯 자체는 지우지
/// 않으므로 재발동하면 그대로 이어서 쓴다.
///
/// 서로 다른 id는 완전히 독립된 딕셔너리 엔트리라 여러 버프가 동시에 자유롭게
/// 활성 상태일 수 있다.
///
/// 라벨(SetLabel)은 Trigger와 별도 메서드다 — Trigger가 반환하는 새 단계를 알아야
/// "S1"처럼 단계를 포함한 라벨을 지을 수 있는 버프가 있어서, 호출부가 Trigger 직후
/// CurrentTier로 새 단계를 확인하고 SetLabel로 문구를 지어 넘긴다.
/// </summary>
public sealed class BuffTracker
{
    private sealed class Entry
    {
        public string Label = "";
        public StackingSkillBuff Buff = null!;
    }

    private readonly Dictionary<string, Entry> _buffs = new();
    private readonly List<string> _order = new();

    /// <summary>버프를 발동(또는 재발동)한다. 처음 발동하는 id면 durationSeconds로 새
    /// StackingSkillBuff를 만들어 슬롯에 추가한다 — 이미 있는 id면 durationSeconds는
    /// 무시되고(첫 등록 때 값을 계속 쓴다) 기존 버프의 단계/지속시간만 갱신된다.
    /// maxTier는 호출마다 적용되므로 스킬 강화로 최대 단계가 바뀌어도 바로 반영된다.</summary>
    public void Trigger(string id, int maxTier, double durationSeconds, double nowSeconds)
    {
        if (!_buffs.TryGetValue(id, out var entry))
        {
            entry = new Entry { Buff = new StackingSkillBuff(durationSeconds) };
            _buffs[id] = entry;
            _order.Add(id);
        }
        entry.Buff.Trigger(nowSeconds, maxTier);
    }

    /// <summary>이 버프의 아이콘 표시 문구를 설정 — 등록돼 있지 않은 id면 아무 일도
    /// 안 한다(방어적). 보통 Trigger 직후 CurrentTier로 새 단계를 확인하고 바로
    /// 이어서 부른다.</summary>
    public void SetLabel(string id, string label)
    {
        if (_buffs.TryGetValue(id, out var entry))
            entry.Label = label;
    }

    public int CurrentTier(string id, double nowSeconds) =>
        _buffs.TryGetValue(id, out var entry) ? entry.Buff.CurrentTier(nowSeconds) : 0;

    /// <summary>지금(nowSeconds) 기준으로 살아있는 버프만 슬롯이 생긴 순서대로 반환.</summary>
    public IReadOnlyList<BuffDisplay> ActiveBuffs(double nowSeconds)
    {
        var result = new List<BuffDisplay>();
        foreach (var id in _order)
        {
            var entry = _buffs[id];
            int tier = entry.Buff.CurrentTier(nowSeconds);
            if (tier <= 0)
                continue;
            result.Add(new BuffDisplay(id, entry.Label, tier, entry.Buff.RemainingRatio(nowSeconds)));
        }
        return result;
    }
}
