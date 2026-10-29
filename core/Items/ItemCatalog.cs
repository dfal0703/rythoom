using System;
using System.Collections.Generic;

namespace Rythoom.Core.Items;

/// <summary>아이템 한 종류의 고정 정보 — 표시 이름, HUD 아이콘 칸에 쓰는 한 글자, 희귀도, 전용 무기.</summary>
/// <param name="Rarity">종류마다 고정된 희귀도 — 상자에서 나올 확률(RarityInfo.ItemWeight)과 카드 색이 이걸로 정해진다.</param>
/// <param name="WeaponId">이 무기를 장착했을 때만 상자에서 나오는 무기 전용 아이템이면 그 무기 ID, 아니면 null.</param>
public sealed record ItemInfo(string Name, string Glyph, Rarity Rarity, string? WeaponId = null);

/// <summary>
/// 아이템 종류별 고정 정보를 한 표에 모은 곳 — 이름·기호·희귀도·전용 무기가 파일마다 흩어진 switch에 있으면 새 아이템을
/// 넣을 때 한 곳을 빼먹어도 기본값으로 조용히 넘어간다. 표는 ItemKind 전부를 빠짐없이 채워야 하고, 빠지면 처음 쓰는
/// 순간 바로 예외가 나서 빠뜨린 걸 곧장 알 수 있다. 효과 수치는 ItemEffects, 단계별 설명 문구는 ItemDescriptions.
/// Godot에 의존하지 않는다.
/// </summary>
public static class ItemCatalog
{
    private static readonly IReadOnlyDictionary<ItemKind, ItemInfo> Entries = new Dictionary<ItemKind, ItemInfo>
    {
        [ItemKind.Poison] = new("독", "독", Rarity.Common),
        [ItemKind.Knockback] = new("밀치기", "밀", Rarity.Common),
        [ItemKind.Thorns] = new("가시", "가", Rarity.Common),
        [ItemKind.Slow] = new("슬로우", "슬", Rarity.Common),
        [ItemKind.Lifesteal] = new("흡혈", "혈", Rarity.Rare),
        [ItemKind.Shield] = new("보호막", "막", Rarity.Rare),
        [ItemKind.HitSpeed] = new("질주", "질", Rarity.Rare),
        [ItemKind.HitInvulnerability] = new("무적 시간", "무", Rarity.Rare),
        [ItemKind.Execute] = new("처형", "처", Rarity.Epic),
        [ItemKind.Discernment] = new("안목", "안", Rarity.Epic),
        [ItemKind.Missile] = new("유도 미사일", "미", Rarity.Epic),
        [ItemKind.Revive] = new("부활", "활", Rarity.Legendary),
        [ItemKind.TimeStop] = new("시간 정지", "정", Rarity.Legendary),

        [ItemKind.ShotgunBulletSpeed] = new("고속탄", "고", Rarity.Common, ItemEffects.ShotgunWeaponId),
        [ItemKind.ShotgunSpread] = new("집속 총열", "집", Rarity.Rare, ItemEffects.ShotgunWeaponId),
        [ItemKind.ShotgunMagazine] = new("확장 탄창", "창", Rarity.Rare, ItemEffects.ShotgunWeaponId),
        [ItemKind.ShotgunReloadSpeed] = new("재장전 질주", "재", Rarity.Rare, ItemEffects.ShotgunWeaponId),
        [ItemKind.ShotgunPellets] = new("산탄 증량", "증", Rarity.Epic, ItemEffects.ShotgunWeaponId),
    };

    static ItemCatalog()
    {
        foreach (var item in Enum.GetValues<ItemKind>())
            if (!Entries.ContainsKey(item))
                throw new InvalidOperationException($"ItemCatalog에 {item} 항목이 없습니다.");
    }

    public static ItemInfo InfoOf(ItemKind item) => Entries[item];
}
