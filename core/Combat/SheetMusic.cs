using System.Collections.Generic;
using System.Linq;

namespace Rythoom.Core.Combat;

/// <summary>완성된 한 마디짜리 악보(콤보) 하나 — 예: [불,-,-,-,바람,-,-,-]. Beats는
/// 정박+엇박 8눈금(0, 0.5, 1, ... 3.5) 전부를 인덱스 0~7로 담는다(TickCount=8),
/// 아직 정해지지 않은 눈금은 null. 각 눈금은 BeatNote(원소 ID + 노트 종류) —
/// 대부분은 Single 하나짜리 눈금이고, 롱노트는 HoldStart/Hold/.../HoldEnd가 연속된
/// 눈금에 걸쳐 이어진다. SkillId는 이 악보가 매치됐을 때 무엇을 발동할지 식별하는
/// 키("shotgun_boost" 등) — 빈 악보는 빈 문자열. 단일 원소 콤보는 없음 — 그건
/// PlayerCombat의 평타(정박 한정 Perfect/Great 판정) 담당.
///
/// (2026-08-18 리팩토링: 이 레코드는 예전엔 SheetMusicPreset.cs에 SheetMusicPreset
/// (왼손/오른손 원소 페어 기반 프리셋 — 원소 콤보 시절의 죽은 코드였음)과 함께
/// 있었다. SheetMusicPreset과 그걸 조회하던 core/Combat/SheetMusicLibrary.cs를
/// 통째로 제거하면서, 지금도 살아있는(WeaponSheetMusicLibrary가 쓰는) 이 SheetMusic
/// 레코드만 파일명에 맞게 여기로 옮겼다.)</summary>
public sealed record SheetMusic(string SkillId, IReadOnlyList<BeatNote?> Beats)
{
    /// <summary>정박 사이를 나누는 눈금 수(정박 + 엇박 = 2). Beats 인덱스와 라벨(박자
    /// 번호) 사이를 오갈 때 쓰는 유일한 진실 공급원 — 정박 눈금 인덱스는 항상 이
    /// 배수, 엇박은 그 사이.</summary>
    public const int TicksPerBeat = 2;
    public const int TickCount = 8;

    public bool IsEmpty => Beats.All(b => b is null);
}
