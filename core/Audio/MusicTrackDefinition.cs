namespace Rythoom.Core.Audio;

/// <summary>
/// 음악 트랙 하나의 순수 데이터 — Godot Resource에 의존하지 않는다(Adapter의
/// MusicTrackResource가 .tres ↔ 이 타입 변환을 맡음). SourceBpm은 그 곡의 원래 템포이고,
/// 오디오는 박 격자가 곡 내내 일정하도록 템포를 보정한 것을 전제로 한다.
/// 곡은 처음부터 한 번 재생되고 끝에 닿으면 LoopStartSeconds로 되감겨 그 뒤로 반복한다 —
/// 0이면 처음부터 반복(인트로 없음), 0보다 크면 그 앞 구간이 인트로로 한 번만 재생된다.
/// LoopBars는 반복 구간의 마디 수 — 0이면 LoopStartSeconds부터 파일 끝까지를 반복 구간으로 본다.
/// BeatZeroSeconds는 링의 0번 박이 파일의 몇 초에 놓이는지 — 파일이 곡의 진짜 시작(무음/도입부)부터
/// 있으면 0보다 크고, 게임이 그만큼 리듬 시작을 미룬다(그 앞 구간은 리듬보다 먼저 들린다).
/// </summary>
public sealed record MusicTrackDefinition(
    string Id,
    string Composer,
    double SourceBpm,
    int LoopBars,
    double LoopStartSeconds,
    double BeatZeroSeconds = 0.0
);
