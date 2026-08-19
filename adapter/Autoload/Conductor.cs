using Godot;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// Autoload 싱글톤. 배경음악 유무와 무관하게 리듬이 스스로 계속 도는 시계 —
/// Time.GetTicksUsec()(엔진 절대 시계, Play() 시점 기준 경과 시간)를 매 프레임 새로
/// 읽어 ConductorCore(순수 로직)에 넘긴다. _Process(delta) 누적 방식은 프레임마다
/// 드리프트가 쌓이므로 쓰지 않고, 매번 절대 경과 시간을 다시 계산한다.
///
/// 예전엔 AudioStreamPlayer의 실제 재생 위치(AudioServer 기준)로 동기화했는데, 곡이
/// 미할당이거나(TODO) 루프 없이 끝나버리면 재생 위치가 멈춰서 리듬 전체가 같이
/// 멈추는 문제가 있었다. 지금은 오디오를 리듬의 "동기화 기준"이 아니라 있으면 같이
/// 트는 부가 효과로만 다룬다 — MusicPlayer가 없거나 곡이 없어도 리듬은 계속 돈다.
///
/// 버그 수정(2026-08-18, "여전히 일시정지 중에 버프 시간 흐른다" — 리팩토링 지시
/// "일시정지는 모든 시간의 흐름이 멈추어야 해"가 놓친 마지막 시계): SongPositionSeconds =
/// NowSeconds() - _startSeconds 공식은 Conductor가 Pausable(기본값)이라 일시정지 중엔
/// _PhysicsProcess 자체가 안 불려서 "흐르는 것처럼 보이지"는 않지만, _startSeconds가
/// 일시정지로 멈춰있던 실제 시간만큼 보정되지 않으므로 재개하는 순간 그 구간 전체가
/// 한 번에 "훅" 앞으로 뛴다 — 결과적으로 화면엔 안 보여도 일시정지 시간만큼 그대로
/// 소진된다. SongPositionSeconds를 쓰는 모든 것(BuffTracker의 모든 버프 지속시간,
/// AmmoMagazine 산탄 재장전/과열, SkillCaster의 산탄 난사 자동발사 간격/차지 시간,
/// Conductor 자신의 마디/박자 판정까지)이 전부 이 하나의 시계를 공유하므로 전부 같이
/// 영향을 받았다. 델타 누적으로 바꾸면(GameManager/NoticeCenter처럼) 클래스 설명대로
/// 드리프트가 다시 쌓이므로, 대신 ProcessMode=Always로 일시정지 중에도 계속 불리게
/// 하고 "일시정지 시작 시각"을 기록해뒀다가 재개하는 순간 그동안 흐른 실제 시간만큼
/// _startSeconds를 밀어서 SongPositionSeconds가 점프 없이 그대로 이어지게 한다.
/// </summary>
public partial class Conductor : Node
{
    /// <summary>한 마디를 이루는 비트 수 — RhythmRing 눈금(0~3.5)과 콤보 판정 마디가
    /// 공유하는 기준. 라벨 3.7에서 그 마디가 "거의 끝났다"고 보고 MeasureTail을 쏜다.</summary>
    private const double BeatsPerMeasure = 4.0;
    private const double MeasureTailLabel = 3.7;

    /// <summary>마디가 끝나기 직전(라벨 3.7) 한 번 발신 — RhythmRing 잔상 초기화,
    /// PlayerCombat 콤보 판정 등 "마디 단위로 한 번씩" 필요한 로직이 공유해서 쓴다.</summary>
    [Signal]
    public delegate void MeasureTailEventHandler();

    /// <summary>있으면 Play()/Stop()에 맞춰 같이 재생/정지되는 배경음악. 없어도(null)
    /// 리듬 진행 자체에는 영향 없음 — 순수 부가 효과.</summary>
    [Export] public AudioStreamPlayer? MusicPlayer;
    [Export] public double Bpm = 30.0;

    private ConductorCore _core = null!;
    private double _lastMeasureLabel;
    private bool _isPlaying;
    private double _startSeconds;
    private bool _wasPaused;
    private double _pauseStartSeconds;

    public double SongPositionSeconds { get; private set; }

    public override void _Ready()
    {
        _core = new ConductorCore(Bpm);
        // 일시정지 구간을 직접 감지해 _startSeconds를 보정해야 하므로, 일시정지
        // 중에도 계속 불려야 한다(PauseMenu.cs와 같은 패턴).
        ProcessMode = ProcessModeEnum.Always;
    }

    /// <summary>리듬 시작. 다른 BPM으로 바꾸려면 SetBpm을 먼저 호출. MusicPlayer가
    /// 있으면 같이 재생하지만, 스트림이 없거나 재생에 실패해도 리듬은 무관하게 돈다.</summary>
    public void Play()
    {
        MusicPlayer?.Play();
        _startSeconds = NowSeconds();
        _lastMeasureLabel = 0.0;
        _isPlaying = true;
    }

    public void Stop()
    {
        MusicPlayer?.Stop();
        _isPlaying = false;
    }

    public void SetBpm(double bpm)
    {
        Bpm = bpm;
        _core.SetBpm(bpm);
    }

    /// <summary>현재 비트 기준 가장 가까운 비트까지의 오차(초). 판정 로직에서 사용.</summary>
    public double GetOffsetFromNearestBeat() => _core.GetOffsetFromNearestBeat(SongPositionSeconds);

    public double SecondsPerBeat => _core.SecondsPerBeat;

    /// <summary>현재 비트 내 위상 (0~1, 0 = 정박) — RhythmRing 마커 애니메이션에 사용.</summary>
    public double GetBeatPhase() => _core.GetBeatPhase(SongPositionSeconds);

    /// <summary>현재 비트 위상을 마디 눈금 라벨 스케일(0 이상 4 미만)로 환산 — 꼭짓점
    /// 4개가 정박(0/1/2/3), 각 변 중점이 엇박(.5)인 RhythmRing 좌표계와 동일.</summary>
    public double GetMeasureLabel() => GetBeatPhase() * BeatsPerMeasure;

    public override void _PhysicsProcess(double delta)
    {
        // ProcessMode.Always라 일시정지 중에도 이 함수 자체는 계속 불린다 — 그래서
        // 일시정지 시작 시각을 여기서 직접 기록해뒀다가, 재개하는 순간 그 구간만큼
        // _startSeconds를 밀어서 SongPositionSeconds가 점프 없이 이어지게 한다.
        if (GetTree().Paused)
        {
            if (!_wasPaused)
            {
                _pauseStartSeconds = NowSeconds();
                _wasPaused = true;
            }
            return;
        }
        if (_wasPaused)
        {
            _startSeconds += NowSeconds() - _pauseStartSeconds;
            _wasPaused = false;
        }

        if (!_isPlaying)
            return;

        SongPositionSeconds = NowSeconds() - _startSeconds;

        double measureLabel = GetMeasureLabel();
        if (_lastMeasureLabel < MeasureTailLabel && measureLabel >= MeasureTailLabel)
            EmitSignal(SignalName.MeasureTail);
        _lastMeasureLabel = measureLabel;
    }

    private static double NowSeconds() => Time.GetTicksUsec() / 1_000_000.0;
}
