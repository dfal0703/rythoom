using System;
using System.Collections.Generic;

namespace Rythoom.Core.Items;

/// <summary>
/// 한 판 동안 상자에서 얻은 아이템 — 아이템마다 중첩 단계(0 = 없음, 최대 ItemEffects.MaxLevel)만 기억한다.
/// 같은 아이템을 또 얻으면 한 단계 강해진다. 효과 수치는 단계로 ItemEffects에서 읽는다. "안목"이 쌓는 거절 횟수도 여기서 든다.
/// Godot에 의존하지 않는다.
/// </summary>
public sealed class PlayerItems
{
    private readonly int[] _levels = new int[Enum.GetValues<ItemKind>().Length];

    public int LevelOf(ItemKind item) => _levels[(int)item];

    /// <summary>"안목"을 가진 채로 아이템을 받지 않은 횟수(최대 ItemEffects.DiscernmentMaxDeclines).</summary>
    public int DeclineCount { get; private set; }

    /// <summary>"안목"이 상자 아이템의 희귀도 확률에 주는 행운 — 안목이 없거나 한 번도 안 거절했으면 0.</summary>
    public double Luck => ItemEffects.DiscernmentLuck(LevelOf(ItemKind.Discernment), DeclineCount);

    /// <summary>상자의 아이템을 받지 않았다고 기록한다 — "안목"을 가진 동안만 쌓인다.</summary>
    public void RegisterDecline()
    {
        if (LevelOf(ItemKind.Discernment) > 0 && DeclineCount < ItemEffects.DiscernmentMaxDeclines)
            DeclineCount++;
    }

    public bool IsMaxed(ItemKind item) => LevelOf(item) >= ItemEffects.MaxLevel;

    /// <summary>아이템을 한 단계 올리고(최대 단계에서 멈춤) 새 단계를 반환한다.</summary>
    public int Add(ItemKind item)
    {
        if (!IsMaxed(item))
            _levels[(int)item]++;
        return LevelOf(item);
    }

    /// <summary>아이템을 한 단계 줄이고(부활처럼 쓰면 사라지는 아이템) 새 단계를 반환한다 — 없으면 0 그대로.</summary>
    public int Consume(ItemKind item)
    {
        if (_levels[(int)item] > 0)
            _levels[(int)item]--;
        return LevelOf(item);
    }

    /// <summary>가진 아이템을 정의된 순서대로 반환한다.</summary>
    public IEnumerable<ItemKind> Owned()
    {
        foreach (var item in Enum.GetValues<ItemKind>())
            if (LevelOf(item) > 0)
                yield return item;
    }

    /// <summary>Roll이 뽑을 수 있는 아이템이 남아 있는지(전부 최대 단계가 아닌지). isAvailable로 지금 나올 수 없는
    /// 아이템(다른 무기 전용 등)을 뺀다.</summary>
    public bool CanRoll(Func<ItemKind, bool>? isAvailable = null)
    {
        foreach (var item in Enum.GetValues<ItemKind>())
            if (!IsMaxed(item) && (isAvailable is null || isAvailable(item)))
                return true;
        return false;
    }

    /// <summary>아직 최대 단계가 아닌 아이템 중 하나를 뽑는다 — 희귀도를 먼저 확률(RarityInfo.ItemWeight)대로
    /// 정하고 그 희귀도의 후보 안에서는 같은 확률이다. 전부 최대면 null. isAvailable로 지금 나올 수 없는 아이템을 뺀다.</summary>
    public ItemKind? Roll(Random random, Func<ItemKind, bool>? isAvailable = null)
    {
        var candidates = new List<ItemKind>();
        foreach (var item in Enum.GetValues<ItemKind>())
            if (!IsMaxed(item) && (isAvailable is null || isAvailable(item)))
                candidates.Add(item);

        if (candidates.Count == 0)
            return null;

        Rarity rarity = RarityInfo.RollItem(random, r => candidates.Exists(c => ItemEffects.RarityOf(c) == r), Luck);
        var tier = candidates.FindAll(c => ItemEffects.RarityOf(c) == rarity);
        return tier[random.Next(tier.Count)];
    }

    public void Clear()
    {
        Array.Clear(_levels);
        DeclineCount = 0;
    }
}
