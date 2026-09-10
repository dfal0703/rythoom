using Godot;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Autoload;

/// <summary>
/// Autoload 싱글톤. 배경음악 유무와 무관하게 리듬이 스스로 계속 도는 시계 —
/// Time.GetTicksUsec()(엔진 절대 시계)를 매 프레임 새로 읽어 ConductorCore(순수
/// 로직)에 넘긴다. 드리프트를 막기 위해 _Process(delta) 누적 대신 매번 절대 경과
/// 시간을 다시 계산한다. MusicPlayer는 있으면 같이 재생되는 부가 효과일 뿐이고,
/// 리듬 진행 자체는 오디오 유무와 무관하게 계속 돈다.
///
/// SongPositionSeconds = NowSeconds() - _startSeconds 공식은 일시정지 보정이 필요하다
/// — ProcessMode=Always로 일시정지 중에도 계속 불리게 하고, 일시정지 시작 시각을
/// 기록해뒀다가 재개 시 그 구간만큼 _startSeconds를 밀어서 점프 없이 이어지게 한다.
/// SongPositionSeconds는 BuffTracker/AmmoMagazine/SkillCaster/마디·박자 판정까지 전부
/// 공유하는 단일 시계라 이 보정이 전부에 함께 적용된다.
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
