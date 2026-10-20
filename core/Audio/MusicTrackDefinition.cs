namespace Rythoom.Core.Audio;

/// <summary>
/// 음악 트랙 하나의 순수 데이터 — Godot Resource에 의존하지 않는다(Adapter의
/// MusicTrackResource가 .tres ↔ 이 타입 변환을 맡음). 오디오는 첫 박이 맨 앞(0초)에
/// 오도록 내보낸 것을 전제로 하고, SourceBpm은 그 곡의 원래 템포다. LoopBars는 한
/// 번 재생할 마디 수 — 0이면 파일 길이 전체를 한 바퀴로 본다.
/// </summary>
public sealed record MusicTrackDefinition(
    string Id,
    string Composer,
    double SourceBpm,
    int LoopBars
);
