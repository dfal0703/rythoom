namespace Rythoom.Core.Audio;

/// <summary>
/// 음악 트랙 하나의 순수 데이터 — Godot Resource에 의존하지 않는다(Adapter의
/// MusicTrackResource가 .tres ↔ 이 타입 변환을 맡음). 오디오는 첫 박이 맨 앞(0초)에
/// 오도록 내보낸 것을 전제로 하고, SourceBpm은 그 곡의 원래 템포다.
/// 곡은 처음부터 한 번 재생되고 끝에 닿으면 LoopStartSeconds로 되감겨 그 뒤로 반복한다 —
/// 0이면 처음부터 반복(인트로 없음), 0보다 크면 그 앞 구간이 인트로로 한 번만 재생된다.
/// LoopBars는 반복 구간의 마디 수 — 0이면 LoopStartSeconds부터 파일 끝까지를 반복 구간으로 본다.
/// </summary>
public sealed record MusicTrackDefinition(
    string Id,
    string Composer,
    double SourceBpm,
    int LoopBars,
    double LoopStartSeconds
);
