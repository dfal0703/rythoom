namespace Rythoom.Core.Combat;

/// <summary>악보 한 눈금이 롱노트에서 맡는 역할 — Single은 단일 노트, HoldStart/
/// Hold/HoldEnd는 연속된 눈금에 걸쳐 하나의 롱노트를 이룬다. 실제 판정 로직은
/// adapter/Player/PlayerCombat 참고, 여기는 순수 데이터.</summary>
public enum NoteKind
{
    Single,
    HoldStart,
    Hold,
    HoldEnd,
}

/// <summary>악보 한 눈금의 내용 — 원소 ID + 노트 종류. 문자열에서 암시적으로
/// 변환 가능(단일 노트로 취급)해서 배열 리터럴에 "fire", null처럼 문자열을 그대로
/// 쓸 수 있다.</summary>
public sealed record BeatNote(string ElementId, NoteKind Kind = NoteKind.Single)
{
    public static implicit operator BeatNote(string elementId) => new(elementId);
}
