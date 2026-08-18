namespace Rythoom.Core.Combat;

/// <summary>
/// 탄창 하나의 순수 로직(예: 산탄총 잔탄 10발, 2026-08-14 사용자 요청) — 잔탄 수와
/// 재장전 진행을 추적한다. Godot에 의존하지 않는다 — 실제 시간 소스(Conductor.
/// SongPositionSeconds 등)는 Adapter가 매 호출마다 nowSeconds로 주입한다.
///
/// 재장전 완료 처리는 IsReloading이 불릴 때마다 지연 적용된다(완료 시각을 지났으면
/// 그 순간 탄창을 채우고 재장전 상태를 끔) — TryConsume/StartReload/
/// ReloadRemainingRatio 전부 내부적으로 IsReloading을 거치므로 어느 메서드를 먼저
/// 불러도(또는 UI가 매 프레임 폴링만 해도) 상태가 항상 최신으로 맞는다.
/// </summary>
public sealed class AmmoMagazine
{
    /// <summary>2026-08-18 사용자 요청: "전탄 보유 중으로부터, 모든 탄 4초 안에
    /// 사용시, 난사처럼 과열 걸려서 재장전 시간 2배 걸리게 해줘" → 재수정: "과열
    /// 시간 3초로 줄여" — 탄창이 가득 찬 상태에서 소비가 시작된 시각
    /// (_depletionStartSeconds)을 기억해뒀다가, 그로부터 OverheatWindowSeconds
    /// (3초)안에 탄창이 완전히(0발까지) 소진되면 평소 배율 대신
    /// OverheatReloadMultiplier(난사 과열과 동일 2배)로 재장전을 건다. 탄창이 가득
    /// 찬 상태가 아닐 때(이미 몇 발 쓴 상태)의 소비는 이 시각을 갱신하지 않는다 —
    /// "전탄 보유 중으로부터"라는 조건이 항상 최초로 쏜 순간을 기준으로 삼아야
    /// 하기 때문.</summary>
    private const double OverheatWindowSeconds = 3.0;
    private const double OverheatReloadMultiplier = 2.0;
    private double _depletionStartSeconds = double.NegativeInfinity;

    private readonly int _maxAmmo;
    private readonly double _reloadSeconds;
    private double _reloadCompleteAtSeconds = double.NegativeInfinity;
    /// <summary>이번 재장전에 실제로 걸리는 시간(초) — 과열 등으로 배율이 곱해질 수
    /// 있어(StartReload의 durationMultiplier) _reloadSeconds(기본값)와 다를 수 있다.
    /// ReloadRemainingRatio가 이 값 기준으로 남은 비율을 계산한다.</summary>
    private double _currentReloadDurationSeconds;
    private bool _reloading;

    public int MaxAmmo => _maxAmmo;
    public int Ammo { get; private set; }

    /// <summary>지금(또는 방금 끝난) 재장전이 "과열"(2배 등 배율이 곱해진) 재장전인지 —
    /// AmmoHud가 폴링해서 연기 이펙트를 보여주는 데 쓴다(2026-08-14 사용자 요청:
    /// "난사 후에는 과열로 인해 재장전 시간이 2배로"). 재장전이 끝나면 false로
    /// 돌아간다.</summary>
    public bool IsOverheated { get; private set; }

    public AmmoMagazine(int maxAmmo, double reloadSeconds)
    {
        _maxAmmo = maxAmmo;
        _reloadSeconds = reloadSeconds;
        Ammo = maxAmmo;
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
    /// 오래 걸리는 재장전(과열 등)을 표현할 수 있다.</summary>
    public void StartReload(double nowSeconds, double durationMultiplier = 1.0, bool overheated = false)
    {
        if (IsReloading(nowSeconds) || Ammo >= _maxAmmo)
            return;
        _reloading = true;
        _currentReloadDurationSeconds = _reloadSeconds * durationMultiplier;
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

    /// <summary>탄창을 즉시 가득 채운다(재장전 대기시간 없이) — 스킬 효과("산탄 난사":
    /// 발동 즉시 탄창 완충, 2026-08-14 사용자 요청) 등에서 쓴다. 진행 중이던 재장전은
    /// 취소된다.</summary>
    public void RefillInstantly()
    {
        Ammo = _maxAmmo;
        _reloading = false;
        IsOverheated = false;
    }

    /// <summary>탄창을 강제로 완전히 비우고 "과열" 재장전을 시작한다 —
    /// 재장전 시간이 durationMultiplier배로 늘어나고, 그동안 IsOverheated가 true라
    /// UI가 연기 이펙트를 보여줄 수 있다. "산탄 난사"처럼 자동 발사가 탄약을
    /// 소모하지 않는 스킬이 끝난 뒤 대가로 탄창을 비우는 용도(2026-08-14 사용자
    /// 요청: "난사 후에는 무조건 모든 탄 사라지고, 재장전을 해" +
    /// "과열로 인해 재장전 시간이 2배로").</summary>
    public void ForceEmptyAndReload(double nowSeconds, double durationMultiplier)
    {
        Ammo = 0;
        StartReload(nowSeconds, durationMultiplier, overheated: true);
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
