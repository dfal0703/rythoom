namespace Rythoom.Core.Combat;

/// <summary>악보 한 눈금이 롱노트에서 맡는 역할. Single은 기존 단일 노트와 동일 —
/// 그 눈금 한 번만 맞으면 끝. HoldStart/Hold/HoldEnd는 연속된 눈금에 걸쳐 하나의
/// 롱노트를 이루며, 시작 눈금을 누른 채로 끝 눈금까지 놓지 않아야 그 구간 전체가
/// 하나의 인정된 입력으로 기록된다 — 실제 판정(누르고 있는 동안 다음 눈금마다
/// Hold로 채워나가는 로직)은 adapter/Player/PlayerCombat 참고, 여기는 순수
/// 데이터일 뿐.</summary>
public enum NoteKind
{
    Single,
    HoldStart,
    Hold,
    HoldEnd,
}

/// <summary>악보 한 눈금의 내용 — 어떤 원소를, 어떤 노트 종류로. 기존 코드가
/// string?로 원소 ID만 다루던 자리를 대체한다. 문자열에서 암시적으로 변환
/// 가능(단일 노트로 취급)해서 SheetMusicLibrary의 배열 리터럴이 롱노트가 아닌
/// 눈금은 예전 그대로("fire", null, ...) 쓸 수 있게 했다.</summary>
public sealed record BeatNote(string ElementId, NoteKind Kind = NoteKind.Single)
{
    public static implicit operator BeatNote(string elementId) => new(elementId);
}
