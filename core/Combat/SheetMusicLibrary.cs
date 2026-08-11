using System.Collections.Generic;
using System.Linq;

namespace Rythoom.Core.Combat;

/// <summary>
/// 4개 원소로 만들 수 있는 로드아웃 16종(단일 4 + 복합 4x3=12) 각각에 대응하는
/// SheetMusicPreset을 미리 만들어 보관한다. 대부분의 슬롯은 아직 비어있고,
/// 나중에 원소 콤보 밸런싱이 확정되면 KnownSheets에 데이터만 추가하면 됨.
/// </summary>
public static class SheetMusicLibrary
{
    private static readonly string[] ElementIds = { "fire", "holy", "wind", "earth" };
    private static readonly SheetMusic EmptySheet = new("", new BeatNote?[SheetMusic.TickCount]);

    // 8칸 = 눈금 0, 0.5, 1, 1.5, 2, 2.5, 3, 3.5 (인덱스 0~7).
    private static readonly SheetMusic FireTornado = new("fire_tornado",
        new BeatNote?[] { "fire", null, null, null, "wind", null, null, null }); // [불,-,-,-,바람,-,-,-] (정박만)
    private static readonly SheetMusic FireAura = new("fire_aura",
        new BeatNote?[] { null, null, "fire", null, null, "wind", "fire", null }); // [-,-,불,-,-,바람,불,-] (엇박 포함)

    /// <summary>롱노트 샘플 악보 — 불 레이저. 눈금 1~3.5(인덱스 2~7) 전체가 바람
    /// 롱노트 하나(HoldStart→Hold→...→HoldEnd). 바람 쪽을 눈금 1에서 누른 채로
    /// 3.5까지 놓지 않아야 매치된다.</summary>
    private static readonly SheetMusic FireLaser = new("fire_laser",
        new BeatNote?[]
        {
            null, null,
            new BeatNote("wind", NoteKind.HoldStart),
            new BeatNote("wind", NoteKind.Hold),
            new BeatNote("wind", NoteKind.Hold),
            new BeatNote("wind", NoteKind.Hold),
            new BeatNote("wind", NoteKind.Hold),
            new BeatNote("wind", NoteKind.HoldEnd),
        }); // [-,-,바람(홀드시작),바람(홀드),바람(홀드),바람(홀드),바람(홀드),바람(홀드끝)]

    /// <summary>단독 원소 콤보(불 단일/바람 단일)는 폐지 — 평타(PlayerCombat의 즉시
    /// 발사 시스템)가 그 역할을 대신한다. 여기 남는 건 "여러 눈금에 걸친" 진짜
    /// 콤보뿐. 정박만 쓰는 콤보(화염 토네이도)도 있고 엇박까지 쓰는 콤보(불꽃
    /// 오라), 롱노트가 섞인 콤보(불 레이저)도 있음 — 단, 엇박/롱노트는 평타 견제
    /// 대상이 아니라 콤보 전용이다.
    /// 복합 콤보는 손 순서와 무관하게(어느 손에 뭘 끼든) 연주 가능해야 하므로
    /// RegisterSymmetric으로 양쪽 순서 모두에 등록 — 손 순서 하나만 등록하고 반대
    /// 방향을 깜빡하는 실수를 원천 차단.</summary>
    private static readonly IReadOnlyDictionary<(string Left, string? Right), SheetMusic[]> KnownSheets = BuildKnownSheets();

    private static Dictionary<(string, string?), SheetMusic[]> BuildKnownSheets()
    {
        var sheets = new Dictionary<(string, string?), SheetMusic[]>();
        RegisterSymmetric(sheets, "fire", "wind", FireTornado, FireAura, FireLaser);
        return sheets;
    }

    private static void RegisterSymmetric(
        Dictionary<(string, string?), SheetMusic[]> sheets, string a, string b, params SheetMusic[] combos)
    {
        sheets[(a, b)] = combos;
        sheets[(b, a)] = combos;
    }

    private static readonly IReadOnlyList<SheetMusicPreset> All = BuildAll();

    private static List<SheetMusicPreset> BuildAll()
    {
        var presets = new List<SheetMusicPreset>();

        foreach (var id in ElementIds)
            presets.Add(CreatePreset(id, null));

        foreach (var left in ElementIds)
            foreach (var right in ElementIds)
                if (left != right)
                    presets.Add(CreatePreset(left, right));

        return presets;
    }

    private static SheetMusicPreset CreatePreset(string left, string? right)
    {
        var slots = new SheetMusic[SheetMusicPreset.SlotCount];
        for (int i = 0; i < slots.Length; i++)
            slots[i] = EmptySheet;

        if (KnownSheets.TryGetValue((left, right), out var sheets))
            for (int i = 0; i < sheets.Length; i++)
                slots[i] = sheets[i];

        return new SheetMusicPreset(left, right, slots);
    }

    /// <summary>현재 로드아웃(왼손/오른손 원소 ID)에 대응하는 악보 프리셋을 찾는다.
    /// 한쪽만 있거나 둘 다 같으면 단일 원소 프리셋(손 구분 없음), 둘 다 있고 서로
    /// 다르면 복합 원소 프리셋(손 순서 구분). 둘 다 비어있으면 null.</summary>
    public static SheetMusicPreset? Find(string? leftElementId, string? rightElementId)
    {
        if (leftElementId is not null && rightElementId is not null && leftElementId != rightElementId)
            return All.FirstOrDefault(p => p.LeftElementId == leftElementId && p.RightElementId == rightElementId);

        string? singleId = leftElementId ?? rightElementId;
        return singleId is null
            ? null
            : All.FirstOrDefault(p => p.RightElementId is null && p.LeftElementId == singleId);
    }
}
