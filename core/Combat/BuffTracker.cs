using System.Collections.Generic;

namespace Rythoom.Core.Combat;

/// <summary>버프 바 UI가 그릴 활성 버프 하나의 스냅샷 — 어떤 버프인지(Id), 아이콘에
/// 보여줄 텍스트(Label — 예: "S1", "난사"), 지속시간이 얼마나 남았는지
/// (RemainingRatio, 0~1) 순수 데이터만 담는다. Tier는 판정/데미지 계산 쪽(예:
/// DamageCalculator.ShotgunBoostMultiplier)에서 여전히 쓰므로 같이 들고 있다.</summary>
public readonly record struct BuffDisplay(string Id, string Label, int Tier, double RemainingRatio);

/// <summary>
/// 여러 개의 중첩형 스킬 버프(StackingSkillBuff)를 id로 관리한다(2026-08-14 사용자
/// 요청: "버프들은 새로 생길 때마다 버프 슬롯에 하나씩 추가됨"). 처음 보는 id로
/// Trigger하면 슬롯이 하나 새로 생기고, 이미 있는 id면 그 버프의 단계만
/// 올라간다(StackingSkillBuff.Trigger 그대로). 산탄총 "산탄 강화"가 첫 예시고,
/// 앞으로 다른 무기/스킬이 버프를 추가해도 이 클래스는 손댈 필요 없다.
///
/// ActiveBuffs()는 매 프레임 지금 살아있는 버프만 등록 순서대로 뽑아준다 — 만료된
/// 버프는 자동으로 목록에서 빠진다(별도 정리 호출 불필요, CurrentTier가 0이면
/// 걸러냄). 슬롯 자체(딕셔너리 엔트리)는 지우지 않으므로 재발동하면 그대로 이어서
/// 쓴다.
///
/// 서로 다른 id는 완전히 독립된 딕셔너리 엔트리라, 한 버프를 Trigger해도 다른
/// id의 상태는 절대 안 건드린다 — 즉 모든 버프는 원래부터 서로 자유롭게 동시에
/// 활성 상태일 수 있다("중복 가능", 2026-08-14 사용자 요청으로 재확인 — 예를 들어
/// 산탄 강화가 켜진 채로 산탄 난사를 발동해도 둘 다 각자의 지속시간대로 따로
/// 굴러가고, 산탄 강화의 데미지 배율은 산탄 난사의 자동 연사에도 그대로 곱해진다
/// SkillCaster.AutoFireShotgunSprayShot 참고).
///
/// 라벨(SetLabel)은 Trigger와 별도 메서드다(2026-08-14 재수정: "난사 버프 아이콘은
/// '난사'라고 써진 아이콘으로") — Trigger가 반환하는 새 단계를 알아야 "S1"처럼
/// 단계를 포함한 라벨을 지을 수 있는 버프(산탄 강화)가 있어서, 호출부가 Trigger
/// 직후 CurrentTier로 새 단계를 확인하고 SetLabel로 원하는 문구를 지어 넘긴다.
/// 단계와 무관하게 항상 같은 문구인 버프(예: 산탄 난사의 "난사")는 그냥 고정
/// 문자열을 넘기면 된다.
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

    /// <summary>버프를 발동(또는 재발동)한다. 처음 발동하는 id면 maxTier/durationSeconds로
    /// 새 StackingSkillBuff를 만들어 슬롯에 추가한다 — 이미 있는 id면 이 두 인자는
    /// 무시되고(첫 등록 때 값을 계속 쓴다) 기존 버프의 단계/지속시간만 갱신된다.</summary>
    public void Trigger(string id, int maxTier, double durationSeconds, double nowSeconds)
    {
        if (!_buffs.TryGetValue(id, out var entry))
        {
            entry = new Entry { Buff = new StackingSkillBuff(maxTier, durationSeconds) };
            _buffs[id] = entry;
            _order.Add(id);
        }
        entry.Buff.Trigger(nowSeconds);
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
