using System.Collections.Generic;
using System.Linq;

namespace Rythoom.Core.Combat;

/// <summary>무기 하나에 대응하는 악보 프리셋 — 최대 4개 슬롯(SlotCount)의 콤보
/// 스킬. 무기는 단일 장비라 손 순서 구분이 없다.</summary>
public sealed record WeaponSheetMusicPreset(string WeaponId, IReadOnlyList<SheetMusic> Slots)
{
    public const int SlotCount = 4;

    /// <summary>해금된 스킬(unlockedSkillIds)의 악보만 원래 슬롯 위치에 남기고 나머지
    /// 슬롯은 빈 악보로 바꾼 사본.</summary>
    public WeaponSheetMusicPreset OnlyUnlocked(IReadOnlySet<string> unlockedSkillIds) =>
        this with
        {
            Slots = Slots
                .Select(sheet => !sheet.IsEmpty && unlockedSkillIds.Contains(sheet.SkillId) ? sheet : SheetMusic.Empty)
                .ToArray(),
        };
}

/// <summary>
/// 무기 4종(shotgun/laser/sniper/melee)에 대응하는 SheetMusicPreset을 미리 만들어
/// 보관한다. 대부분의 슬롯은 아직 비어있고, 콤보가 정해지면 KnownSheets에 데이터만
/// 추가하면 됨.
///
/// "산탄 강화"(shotgun_boost): 0박 단일 노트 + 1~3박 롱노트 하나(데미지 배율 버프 —
/// 기본은 재발동 시 지속시간만 갱신되고, 스킬 강화를 하면 단계가 중첩된다.
/// SkillCaster.ActivateShotgunBoost/StackingSkillBuff 참고).
///
/// "지뢰탄"(shotgun_mine): 0~2박 롱노트 + 단일 노트 둘 — 발동하면 "다음 한 발"을
/// 산탄 지뢰로 충전한다(SkillCaster.ChargeShotgunMine 참고).
///
/// "산탄 난사"(shotgun_spray): 뒤 4눈금(2~3.5박)에 단일 노트 넷 — 발동하면 탄창이
/// 즉시 최대로 채워지고 5초간 0.2초마다 자동으로 일반탄(판정 고정 Perfect, 탄약
/// 소모 없음)이 나간다(SkillCaster.ActivateShotgunSpray 참고).
/// </summary>
public static class WeaponSheetMusicLibrary
{
    private static readonly string[] WeaponIds = { "shotgun", "laser", "sniper", "melee" };

    // 8칸 = 눈금 0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5 (인덱스 0~7).
    // [단일(0박)] [-] [롱 시작(1박)] [롱(1.5박)] [롱(2박)] [롱(2.5박)] [롱 끝(3박)] [-]
    // — 1박에서 눌러 3박까지 놓지 않는 롱노트 하나(1~2~3을 잇는다).
    private static readonly SheetMusic ShotgunBoost = new("shotgun_boost",
        new BeatNote?[]
        {
            "shotgun",
            null,
            new BeatNote("shotgun", NoteKind.HoldStart),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.HoldEnd),
            null,
        });

    // [롱 시작(0박)] [롱(0.5박)] [롱(1박)] [롱(1.5박)] [롱 끝(2박)] [단일(2.5박)]
    // [단일(3박)] [-] — 0박에서 눌러 2박까지 놓지 않는 롱노트 + 곧바로 단일 두 번.
    private static readonly SheetMusic ShotgunMine = new("shotgun_mine",
        new BeatNote?[]
        {
            new BeatNote("shotgun", NoteKind.HoldStart),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.HoldEnd),
            "shotgun",
            "shotgun",
            null,
        });

    // [-] [-] [-] [-] [단일(2박)] [단일(2.5박)] [단일(3박)] [단일(3.5박)] — 앞 4눈금은
    // 비우고 뒤 4눈금에 단일 노트 넷.
    private static readonly SheetMusic ShotgunSpray = new("shotgun_spray",
        new BeatNote?[]
        {
            null,
            null,
            null,
            null,
            "shotgun",
            "shotgun",
            "shotgun",
            "shotgun",
        });

    // [롱 시작(0박)] [롱(0.5박)] [롱(1박)] [롱(1.5박)] [롱(2박)] [롱(2.5박)] [롱(3박)]
    // [롱 끝(3.5박)] — 0박에서 눌러 마디 끝(3.5박)까지 놓지 않는 롱노트 하나.
    private static readonly SheetMusic ShotgunImpact = new("shotgun_impact",
        new BeatNote?[]
        {
            new BeatNote("shotgun", NoteKind.HoldStart),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.Hold),
            new BeatNote("shotgun", NoteKind.HoldEnd),
        });

    private static readonly IReadOnlyDictionary<string, SheetMusic[]> KnownSheets = new Dictionary<string, SheetMusic[]>
    {
        ["shotgun"] = new[] { ShotgunBoost, ShotgunMine, ShotgunSpray, ShotgunImpact },
    };

    private static readonly IReadOnlyDictionary<string, WeaponSheetMusicPreset> All = BuildAll();

    private static Dictionary<string, WeaponSheetMusicPreset> BuildAll()
    {
        var presets = new Dictionary<string, WeaponSheetMusicPreset>();
        foreach (var weaponId in WeaponIds)
            presets[weaponId] = CreatePreset(weaponId);
        return presets;
    }

    private static WeaponSheetMusicPreset CreatePreset(string weaponId)
    {
        var slots = new SheetMusic[WeaponSheetMusicPreset.SlotCount];
        for (int i = 0; i < slots.Length; i++)
            slots[i] = SheetMusic.Empty;

        if (KnownSheets.TryGetValue(weaponId, out var sheets))
            for (int i = 0; i < sheets.Length; i++)
                slots[i] = sheets[i];

        return new WeaponSheetMusicPreset(weaponId, slots);
    }

    /// <summary>현재 장착 무기 ID에 대응하는 악보 프리셋을 찾는다. 등록 안 된 무기
    /// ID거나 null이면 null.</summary>
    public static WeaponSheetMusicPreset? Find(string? weaponId) =>
        weaponId is not null && All.TryGetValue(weaponId, out var preset) ? preset : null;
}
