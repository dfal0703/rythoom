using System.Collections.Generic;
using System.Linq;

namespace Rythoom.Core.Combat;

/// <summary>완성된 한 마디짜리 악보(콤보) 하나 — 예: [불,-,-,-,바람,-,-,-]. Beats는
/// 정박+엇박 8눈금(0, 0.5, 1, ... 3.5) 전부를 인덱스 0~7로 담는다(TickCount=8),
/// 아직 정해지지 않은 눈금은 null. 각 눈금은 BeatNote(원소 ID + 노트 종류) —
/// 대부분은 Single 하나짜리 눈금이고, 롱노트는 HoldStart/Hold/.../HoldEnd가 연속된
/// 눈금에 걸쳐 이어진다. SkillId는 이 악보가 매치됐을 때 무엇을 발동할지 식별하는
/// 키("fire_tornado" 등) — 빈 악보는 빈 문자열. 단일 원소 콤보는 없음 — 그건
/// PlayerCombat의 평타(정박 한정 Perfect/Great 판정) 담당.</summary>
public sealed record SheetMusic(string SkillId, IReadOnlyList<BeatNote?> Beats)
{
    /// <summary>정박 사이를 나누는 눈금 수(정박 + 엇박 = 2). Beats 인덱스와 라벨(박자
    /// 번호) 사이를 오갈 때 쓰는 유일한 진실 공급원 — 정박 눈금 인덱스는 항상 이
    /// 배수, 엇박은 그 사이.</summary>
    public const int TicksPerBeat = 2;
    public const int TickCount = 8;

    public bool IsEmpty => Beats.All(b => b is null);
}

/// <summary>
/// 왼손/오른손 로드아웃 하나에 대응하는 프리셋. Slots의 원소 하나하나는 박자가
/// 아니라 "완성된 악보(SheetMusic) 통째 하나"다 — 즉 이 로드아웃으로 연주 가능한
/// 서로 다른 콤보가 최대 4개 존재한다는 뜻(SlotCount=4). 원소 콤보 밸런싱이 아직
/// 기획 확정 전이라 대부분의 슬롯은 빈 악보(모든 눈금이 null)로 채워둔 스캐폴딩 —
/// 실제 콤보가 등록된 슬롯은 SheetMusicLibrary.KnownSheets 참고.
/// 단일 원소 프리셋은 RightElementId가 null(어느 손인지는 구분하지 않음), 복합
/// 원소 프리셋은 둘 다 채워지고 서로 다르다(손 순서를 구분 — 왼손/오른손이 바뀌면
/// 다른 프리셋).
/// </summary>
public sealed record SheetMusicPreset(
    string LeftElementId,
    string? RightElementId,
    IReadOnlyList<SheetMusic> Slots)
{
    public const int SlotCount = 4;
}
