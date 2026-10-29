namespace Rythoom.Core.Combat;

/// <summary>
/// 탄창 하나의 순수 로직 — 잔탄 수와 재장전 진행을 추적한다. Godot에 의존하지 않는다 —
/// 실제 시간 소스(Conductor.SongPositionSeconds 등)는 Adapter가 매 호출마다
/// nowSeconds로 주입한다.
///
/// 재장전 완료 처리는 IsReloading이 불릴 때마다 지연 적용된다(완료 시각을 지났으면
/// 그 순간 탄창을 채우고 재장전 상태를 끔) — TryConsume/StartReload/
/// ReloadRemainingRatio 전부 내부적으로 IsReloading을 거치므로 어느 메서드를 먼저
/// 불러도(또는 UI가 매 프레임 폴링만 해도) 상태가 항상 최신으로 맞는다.
/// </summary>
public sealed class AmmoMagazine
{
    /// <summary>탄창이 가득 찬 상태에서 소비가 시작된 시각(_depletionStartSeconds)을
    /// 기억해뒀다가, 그로부터 OverheatWindowSeconds(3초) 안에 탄창이 완전히(0발까지)
    /// 소진되면 평소 배율 대신 OverheatReloadMultiplier(2배)로 재장전을 건다. 탄창이
    /// 가득 찬 상태가 아닐 때(이미 몇 발 쓴 상태)의 소비는 이 시각을 갱신하지 않는다 —
    /// 기준 시각은 항상 최초로 쏜 순간이어야 하기 때문.</summary>
    private const double OverheatWindowSeconds = 3.0;
    private const double OverheatReloadMultiplier = 2.0;
    private double _depletionStartSeconds = double.NegativeInfinity;

    private int _maxAmmo;
    private double _reloadSeconds;
    private double _reloadCompleteAtSeconds = double.NegativeInfinity;
    /// <summary>이번 재장전에 실제로 걸리는 시간(초) — 과열 등으로 배율이 곱해질 수
    /// 있어(StartReload의 durationMultiplier) _reloadSeconds(기본값)와 다를 수 있다.
    /// ReloadRemainingRatio가 이 값 기준으로 남은 비율을 계산한다.</summary>
    private double _currentReloadDurationSeconds;
    private bool _reloading;

    public int MaxAmmo => _maxAmmo;
    public int Ammo { get; private set; }

    /// <summary>지금(또는 방금 끝난) 재장전이 실제로 걸리는 총 시간(초) —
    /// durationMultiplier/reloadSecondsOverride가 반영된 최종값이라, 재장전 진행
    /// 애니메이션이 사이클 수와 무관하게 항상 고정 시간을 차지해야 하는 구간
    /// (ShotgunViewModel.UpdateReload)이 이 값을 기준으로 나머지 구간(예: 과열로
    /// 늘어난 몫)을 역산하는 데 쓴다.</summary>
    public double CurrentReloadDurationSeconds => _currentReloadDurationSeconds;

    /// <summary>지금(또는 방금 끝난) 재장전이 "과열"(배율이 곱해진) 재장전인지 —
    /// AmmoHud가 폴링해서 연기 이펙트를 보여주는 데 쓴다. 재장전이 끝나면 false로
    /// 돌아간다.</summary>
    public bool IsOverheated { get; private set; }

    public AmmoMagazine(int maxAmmo, double reloadSeconds)
    {
        _maxAmmo = maxAmmo;
        _reloadSeconds = reloadSeconds;
        Ammo = maxAmmo;
    }

    /// <summary>탄창 크기를 바꾼다 — 늘어난 만큼 잔탄도 같이 늘고(탄창이 가득 차 있던 만큼 가득 차 있게),
    /// 줄었으면 잔탄이 새 크기를 넘지 않게 자른다. fullReloadSeconds는 새 크기에서 빈 탄창을 다 채우는 기본
    /// 재장전 시간이다(TryConsume의 자동 재장전이 쓴다).</summary>
    public void SetMaxAmmo(int maxAmmo, double fullReloadSeconds)
    {
        maxAmmo = System.Math.Max(1, maxAmmo);
        int gained = maxAmmo - _maxAmmo;
        _maxAmmo = maxAmmo;
        _reloadSeconds = fullReloadSeconds;
        Ammo = gained > 0 ? System.Math.Min(_maxAmmo, Ammo + gained) : System.Math.Min(Ammo, _maxAmmo);
    }

    /// <summary>지금(nowSeconds) 기준 재장전 중인지 — 완료 시각을 지났으면 여기서
    /// 탄창을 채우고 재장전 상태를 끈다(지연 적용).</summary>
    public bool IsReloading(double nowSeconds)
    {
        if (_reloading && nowSeconds >= _reloadCompleteAtSeconds)
        {
            Ammo = _maxAmmo;
            _reloading = false;
            IsOverheated = false;
        }
        return _reloading;
    }

    /// <summary>재장전 시작 — 이미 재장전 중이거나 탄창이 가득 찼으면 아무 일도
    /// 안 한다(R키를 아무 때나 눌러도 안전). durationMultiplier(기본 1배)로 평소보다
    /// 오래 걸리는 재장전(과열 등)을 표현할 수 있다. reloadSecondsOverride를 주면
    /// 생성자의 기본 reloadSeconds 대신 이번 한 번만 그 값을 기준 시간으로 쓴다 —
    /// 잔탄이 얼마나 부족한지에 따라 재장전 시간을 다르게 걸고 싶은 호출부(예: 산탄총의
    /// 잔탄 기반 재장전)가 매번 직접 계산해 넘긴다.</summary>
    public void StartReload(double nowSeconds, double durationMultiplier = 1.0, bool overheated = false,
        double? reloadSecondsOverride = null)
    {
        if (IsReloading(nowSeconds) || Ammo >= _maxAmmo)
            return;
        _reloading = true;
        _currentReloadDurationSeconds = (reloadSecondsOverride ?? _reloadSeconds) * durationMultiplier;
        _reloadCompleteAtSeconds = nowSeconds + _currentReloadDurationSeconds;
        IsOverheated = overheated;
    }

    /// <summary>한 발 소비 시도 — 재장전 중이거나 탄이 없으면 false(호출부는 아무 것도
    /// 쏘면 안 됨). 성공하면 탄을 1 줄이고, 그 결과 0이 되면 자동으로 재장전을
    /// 시작한다 — 전탄 상태에서 시작해 OverheatWindowSeconds 안에 다 썼으면 "과열"
    /// (2배 시간)로, 아니면 평소 배율로.</summary>
    public bool TryConsume(double nowSeconds)
    {
        if (IsReloading(nowSeconds) || Ammo <= 0)
            return false;

        if (Ammo == _maxAmmo)
            _depletionStartSeconds = nowSeconds;

        Ammo--;
        if (Ammo <= 0)
        {
            bool overheated = nowSeconds - _depletionStartSeconds <= OverheatWindowSeconds;
            StartReload(nowSeconds, overheated ? OverheatReloadMultiplier : 1.0, overheated);
        }
        return true;
    }

    /// <summary>탄창을 즉시 가득 채운다(재장전 대기시간 없이) — "산탄 난사" 같은 스킬
    /// 효과(발동 즉시 탄창 완충)에서 쓴다. 진행 중이던 재장전은 취소된다.</summary>
    public void RefillInstantly()
    {
        Ammo = _maxAmmo;
        _reloading = false;
        IsOverheated = false;
    }

    /// <summary>탄창을 강제로 완전히 비우고 재장전을 시작한다 — durationMultiplier가 1보다
    /// 크면 재장전 시간이 그만큼 늘어나는 "과열" 재장전이라 그동안 IsOverheated가 true가 되어
    /// UI가 연기 이펙트를 보여줄 수 있고, 1 이하면 평소 재장전이다. "산탄 난사"처럼 자동 발사가
    /// 탄약을 소모하지 않는 스킬이 끝난 뒤 대가로 탄창을 비우는 용도.</summary>
    public void ForceEmptyAndReload(double nowSeconds, double durationMultiplier)
    {
        Ammo = 0;
        StartReload(nowSeconds, durationMultiplier, overheated: durationMultiplier > 1.0);
    }

    /// <summary>재장전 진행률(1=막 시작, 0=끝났거나 재장전 아님) — 진행 바가
    /// "남은 비율"로 그대로 채움 폭에 쓰기 좋게. 과열 재장전처럼 실제 소요 시간이
    /// 늘어난 경우 그 늘어난 시간(_currentReloadDurationSeconds) 기준으로 계산한다.</summary>
    public double ReloadRemainingRatio(double nowSeconds)
    {
        if (!IsReloading(nowSeconds))
            return 0.0;
        double remaining = _reloadCompleteAtSeconds - nowSeconds;
        return System.Math.Clamp(remaining / _currentReloadDurationSeconds, 0.0, 1.0);
    }
}
