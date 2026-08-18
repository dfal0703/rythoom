using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Core.Combat;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Player;

/// <summary>
/// 판정이 끝난 뒤 "실제로 뭐가 나가는지"만 담당 — PlayerCombat에서 분리했다.
/// PlayerCombat은 눈금 채점/롱노트 추적(언제, 얼마나 잘 쳤는지)에 집중하고, 여기는
/// 그 결과로 어떤 투사체/스킬 이펙트를 어디에 스폰할지만 안다 — 둘을 한 클래스에
/// 두면 판정 로직(가장 세심하게 다뤄야 하는 부분)이 스킬별 스폰 디테일에 묻힌다.
/// 씬 인스턴스화 자체는 여전히 Godot API(AddChild, 레이캐스트 등)에 의존하므로
/// Core로 보낼 수는 없고 Adapter에 남는다.
/// </summary>
public sealed class SkillCaster
{
    private readonly FpsController _controller;
    private readonly GameManager _gameManager;
    private readonly Conductor _conductor;
    private readonly PackedScene _projectileScene;
    private readonly PackedScene _fireTornadoScene;
    private readonly PackedScene _fireAuraScene;
    private readonly PackedScene _fireLaserScene;
    private readonly PackedScene _shotgunMineScene;
    private readonly float _muzzleOffset;
    private readonly float _fireTornadoMaxRange;

    /// <summary>몸(FpsController)이 아니라 카메라의 자식으로 붙이는 레이저의 시작점 —
    /// 카메라 정중앙 축에서 살짝 비켜서(HandOrbs의 오른손 구체와 같은 자리, 총기
    /// 뷰모델처럼) 둔다. 위치·방향이 카메라와 정확히 일치하면(Vector3.Zero) 고개를
    /// 돌려도 화면상 위치가 안 변해서 화면에 붙은 스티커처럼 보이는 문제가 있었다 —
    /// 살짝 비켜두면 조준점(화면 중앙)으로 수렴하는 대각선으로 보여서 원근감이 생긴다.</summary>
    private static readonly Vector3 LaserMuzzleOffset = new(0.3f, -0.25f, 0f);

    /// <summary>산탄총 콤보 스킬 "산탄 강화"(shotgun_boost, 2026-08-14 사용자 요청) —
    /// 재발동마다 단계가 1→2→3으로 오르고 지속시간이 7초(2026-08-14 재수정:
    /// 6→7초)로 갱신되는 중첩형 버프. 실제 데미지 배율은 Core.Combat.
    /// DamageCalculator.ShotgunBoostMultiplier가 갖고 있고, 여기서는 "지금 몇
    /// 단계인지"만 추적한다(ActivateShotgunBoost/ShotgunBoostTier). 버프 바 아이콘
    /// 문구는 "1강"/"2강"/"3강"(2026-08-14 재수정: "S1" 형식에서 변경).
    ///
    /// _buffs(BuffTracker)는 산탄 강화 하나만 있는 지금도 이미 범용 버프 시스템이다
    /// (2026-08-14, "이렇게 하는김에 버프 시스템을 만들자" 요청) — 다른 무기/스킬이
    /// 나중에 또 다른 버프를 Trigger해도 이 클래스나 BuffBar UI를 손댈 필요 없이
    /// 슬롯이 하나 더 늘어난다.</summary>
    private const string ShotgunBoostId = "shotgun_boost";
    private const int ShotgunBoostMaxTier = 3;
    private const double ShotgunBoostDurationSeconds = 7.0;
    private readonly BuffTracker _buffs = new();

    /// <summary>"지뢰탄" 콤보(shotgun_mine, 2026-08-14)로 충전된 한 발의 스프레드/
    /// 펠릿 수 배율 — 일반탄 대비 스프레드 5.5배(2026-08-18 재수정: "지뢰탄의
    /// 탄퍼짐 조금만 늘려줘" — 이전 5배에서 소폭 상향), 펠릿 수 3배(2026-08-14
    /// 재수정, 사용자 지정 — 이전 3배/2배에서 상향). 펠릿 수는 FireShotgun이
    /// 넘겨준 pelletCount(기본 공격이면 weapon.PelletCount, 차지 공격이면 이미
    /// ChargePelletCountMultiplier가 곱해진 값) 위에 곱해지므로, 차지로 쏜
    /// 지뢰탄은 차지 보너스와 지뢰 보너스가 함께 반영된다(2026-08-14 사용자
    /// 요청: "충전된 지뢰탄도 차지에 의한 영향을 받아야 해").</summary>
    /// <summary>2026-08-18 사용자 요청: "탄 발사시 조금의 화면 흔들림을 넣어줘.
    /// (산탄총에만 적용)" → 재수정: "카메라 흔들림이 전혀 안느껴져. 다시" — 처음
    /// 값(0.25)은 FpsController.Shake의 감쇠 구조(트라우마 제곱)와 겹쳐 사실상
    /// 안 보일 정도로 작았다. 산탄총이 실제로 뭔가를 쏘는 두 지점(FireShotgunPellets/
    /// FireShotgunMines, 기본/차지/난사 자동발사/충격탄 반동샷 전부 이 둘을 거침)
    /// 에서 한 번씩 FpsController.Shake를 호출한다. 다른 무기(레이저/저격/근접)는
    /// 아직 이 발사 경로를 안 쓰므로 자연히 흔들리지 않는다.</summary>
    private const float ShotgunFireShakeTrauma = 0.8f;

    private const string ShotgunMineId = "shotgun_mine";
    private const double ShotgunMineSpreadMultiplier = 5.5;
    private const double ShotgunMinePelletCountMultiplier = 3.0;
    /// <summary>지뢰 하나가 실제로 터질 때의 데미지 배율(2026-08-14 사용자 요청:
    /// "지뢰 산탄의 데미지 더 늘려줘") — 일반 펠릿과 같은 기본 공식(FireShotgun이
    /// 넘겨준 boosted damagePerPellet, 즉 판정/차지/산탄 강화가 이미 반영된 값)
    /// 위에 한 번 더 곱한다.</summary>
    private const double ShotgunMineDamageMultiplier = 2.0;

    /// <summary>차지 데미지가 최대 배율(weapon.ChargeDamageMultiplier)에 도달하는
    /// 데 걸리는 시간 — 무기 BPM 기준 2박(secondsPerBeat*2)만큼 누르면 꽉 찬다
    /// (2026-08-14 사용자 요청: "모든 산탄은 차지 시간에 비례해서 데미지가
    /// 강해져야 해" — DamageCalculator.ChargeDamageScale 참고).</summary>
    private const double ShotgunFullChargeBeats = 2.0;

    /// <summary>산탄총 콤보 스킬 "산탄 난사"(shotgun_spray, 2026-08-14 사용자 요청) —
    /// 발동 즉시 탄창이 최대로 채워지고, 3초(2026-08-14 재수정: 5→3→4→3초) 동안
    /// ShotgunSprayIntervalSeconds(2026-08-18 재수정: "난사 스킬의 사격 간격 더
    /// 줄여줘" — 0.2→0.12→0.15초)마다 자동으로 일반탄이 나간다(판정 고정 Perfect,
    /// 탄약 소모 없음). MaxTier=1이라 재발동해도 단계는 그대로고 지속시간/탄창
    /// 완충만 갱신된다(BuffTracker 재사용 — 산탄 강화와 같은 인프라, 여긴 그냥
    /// 단일 단계 버프로만 쓴다). 버프 바 아이콘 문구는 항상 "난사" 고정
    /// (BuffTracker.SetLabel).
    ///
    /// 대가로 난사가 끝나면 탄창이 비고 "과열" 재장전이 걸린다(2026-08-14 사용자
    /// 요청: "난사 후에는 과열로 인해 재장전 시간이 2배로") — Tick()의 활성→비활성
    /// 전환 처리 참고.</summary>
    private const string ShotgunSprayId = "shotgun_spray";
    private const string ShotgunSprayLabel = "난사";
    private const int ShotgunSprayMaxTier = 1;
    private const double ShotgunSprayDurationSeconds = 3.0;
    private const double ShotgunSprayIntervalSeconds = 0.15;
    private const double ShotgunOverheatReloadMultiplier = 2.0;

    /// <summary>산탄총 콤보 스킬 "충격탄"(shotgun_impact, 2026-08-14 사용자 요청) —
    /// 바라보는 방향으로 일반탄을 한 발 쏘고, 그 반동으로 반대 방향으로 튕겨나간다.
    /// 발사 자체는 AutoFireShotgunSprayShot과 같은 방식(판정 고정 Perfect, 탄약
    /// 소모 없음, 산탄 강화 배율은 그대로 적용) — 탄창 상태와 무관하게 항상 나가야
    /// 이동기로서 신뢰할 수 있기 때문. 비행/무적/몬스터 충돌 무시는 FpsController.
    /// LaunchImpact가 맡는다(ImpactFlightSeconds 동안 지속).</summary>
    private const string ShotgunImpactId = "shotgun_impact";

    /// <summary>반동으로 튕겨나가는 속도(m/s) — FpsController.MoveSpeed(6)보다 훨씬
    /// 커야 "공중 점프 잡기술"로 쓸 만한 높이/거리가 나온다(사용자 지정 없음, 초기
    /// 튜닝값 — 너무 약하면 무의미, 너무 세면 맵 밖으로 날아갈 수 있어 추후 피드백에
    /// 맞춰 조정할 것).</summary>
    private const float ShotgunImpactLaunchSpeed = 18f;

    /// <summary>발사 순간 플레이어 위치에 퍼지는 충격파 이펙트(ShockwaveEffect)의
    /// 최종 반경(m, 2026-08-14 사용자 요청: "발사시 충격파가 퍼지는 이펙트 만들어줘"
    /// → 재수정: "충격파 크기 조금만 키워주고", 3 → 4 → "충격탄 범위 1칸만 더
    /// 늘려주라", 4 → 5).</summary>
    private const float ShotgunImpactShockwaveRadius = 5f;

    /// <summary>충격파가 반경 안 몬스터에게 주는 데미지(2026-08-14 사용자 요청:
    /// "충격파에 조금의 데미지" → "2정도의 데미지") — 판정/차지/산탄 강화와 무관한
    /// 고정값. 반경 안 몬스터를 충격파 중심(플레이어 위치)으로 끌어당기는 효과
    /// (Enemy.Pull)도 데미지와 함께 건다.</summary>
    private const double ShotgunImpactShockwaveDamage = 2.0;

    /// <summary>충격파에 끌려오는 몬스터의 이동 속도(m/s) — PullDuration(Enemy.cs,
    /// 0.5초) 동안 이 속도로 충격파 중심을 향해 끌려온다(2026-08-14 재수정:
    /// "끌어당김 효과 더 강하게" — 14 → 26, PullDuration도 0.35 → 0.5초로 늘려서
    /// 더 멀리, 더 확실하게 중앙까지 끌려오게 했다).</summary>
    private const float ShotgunImpactPullSpeed = 26f;

    /// <summary>다음 자동 연사가 나갈 시각(Conductor.SongPositionSeconds 기준) —
    /// Tick()이 매 프레임 이 시각을 지났는지만 확인한다.</summary>
    private double _shotgunSprayNextFireAtSeconds = double.PositiveInfinity;

    /// <summary>직전 프레임에 산탄 난사가 활성 상태였는지 — Tick()이 "활성→비활성"
    /// 전환 순간을 딱 한 번 잡아서 탄창을 강제로 비우고 재장전을 걸 때 쓴다
    /// (2026-08-14 사용자 요청: "난사 후에는 무조건 모든 탄 사라지고, 재장전을 해").</summary>
    private bool _shotgunSprayWasActive;

    /// <summary>산탄총 전용 탄창(2026-08-14 사용자 요청: "산탄총에서만 특수 UI",
    /// 잔탄 10발/재장전 1.5초 — shotgun.tres의 MaxAmmo/ReloadSeconds). 다른 무기는
    /// MaxAmmo가 0이라 이 필드를 안 쓴다(FireBasicAttack/FireChargeAttack의
    /// WeaponKind.Shotgun 분기에서만 소비).</summary>
    private readonly AmmoMagazine _shotgunAmmo;

    /// <summary>산탄총 콤보 스킬 "지뢰탄"(shotgun_mine, 2026-08-14 사용자 요청) —
    /// 발동해도 그 자리에서 뭔가 나가지 않는다. 대신 "다음 한 발"을 산탄 지뢰로
    /// 충전해두고(이 플래그), 그다음 좌/우클릭 발사(FireShotgun)에서 한 번만
    /// 소비된다. 재장전을 거쳐도(탄만 채워질 뿐) 유지된다 — 탄약과는 독립된
    /// 상태라서.</summary>
    private bool _shotgunMineCharged;

    public SkillCaster(FpsController controller, GameManager gameManager, Conductor conductor,
        PackedScene projectileScene, PackedScene fireTornadoScene, PackedScene fireAuraScene, PackedScene fireLaserScene,
        PackedScene shotgunMineScene, float muzzleOffset, float fireTornadoMaxRange)
    {
        _controller = controller;
        _gameManager = gameManager;
        _conductor = conductor;
        _projectileScene = projectileScene;
        _fireTornadoScene = fireTornadoScene;
        _fireAuraScene = fireAuraScene;
        _fireLaserScene = fireLaserScene;
        _shotgunMineScene = shotgunMineScene;
        _muzzleOffset = muzzleOffset;
        _fireTornadoMaxRange = fireTornadoMaxRange;

        _shotgunAmmo = _gameManager.TryGetWeapon("shotgun", out WeaponDefinition shotgunDef)
            ? new AmmoMagazine(shotgunDef.MaxAmmo, shotgunDef.ReloadSeconds)
            : new AmmoMagazine(10, 1.5); // 리소스 로드 실패 시 안전망 기본값.
    }

    /// <summary>지금 유효한 산탄 강화 단계(0=비활성, 1~3).</summary>
    public int ShotgunBoostTier => _buffs.CurrentTier(ShotgunBoostId, _conductor.SongPositionSeconds);

    /// <summary>지금 살아있는 버프 전부(등록 순) — BuffBar UI가 PlayerCombat.ActiveBuffs를
    /// 거쳐 폴링해서 아이콘(네모 칸) + 지속시간 바로 한 줄에 그린다.</summary>
    public IReadOnlyList<BuffDisplay> ActiveBuffs => _buffs.ActiveBuffs(_conductor.SongPositionSeconds);

    /// <summary>산탄총 잔탄/최대 탄약/재장전 상태 — AmmoHud가 PlayerCombat을 거쳐
    /// 폴링해서 ▷ 아이콘 세로 나열과 "reloading..." + 진행 바를 그린다.</summary>
    public int ShotgunAmmo => _shotgunAmmo.Ammo;
    public int ShotgunMaxAmmo => _shotgunAmmo.MaxAmmo;
    public bool IsShotgunReloading => _shotgunAmmo.IsReloading(_conductor.SongPositionSeconds);
    public double ShotgunReloadRemainingRatio => _shotgunAmmo.ReloadRemainingRatio(_conductor.SongPositionSeconds);

    /// <summary>다음 한 발이 산탄 지뢰로 충전돼 있는지 — AmmoHud가 폴링해서 "다음
    /// 발사될" 탄약 아이콘을 빨간색으로 표시하는 데 쓴다.</summary>
    public bool IsShotgunMineCharged => _shotgunMineCharged;

    /// <summary>산탄 난사가 지금 활성 상태인지 — AmmoHud가 폴링해서 잔탄 아이콘도
    /// 불타는 듯한 색으로 깜빡이게 하는 데 쓴다(2026-08-14 사용자 요청).</summary>
    public bool IsShotgunSprayActive => _buffs.CurrentTier(ShotgunSprayId, _conductor.SongPositionSeconds) > 0;

    /// <summary>지금 진행 중인 재장전이 난사 직후의 "과열" 재장전인지 — AmmoHud가
    /// 폴링해서 잔탄 아이콘 옆에 연기 이펙트를 보여주는 데 쓴다(2026-08-14 사용자
    /// 요청).</summary>
    public bool IsShotgunOverheated => _shotgunAmmo.IsOverheated;

    /// <summary>매 프레임 PlayerCombat이 호출(PlayerCombat._Process) — "산탄 난사"
    /// 버프가 활성 상태면 ShotgunSprayIntervalSeconds(0.15초)마다 자동으로 일반탄을
    /// 쏜다(판정 고정 Perfect, 탄약 소모 없음, 2026-08-14 사용자 요청). 버프가 막
    /// 끝난 순간(활성→비활성 전환)이면 탄창을 강제로 비우고 평소보다
    /// ShotgunOverheatReloadMultiplier(2배) 오래 걸리는 "과열" 재장전을 시작한다
    /// (2026-08-14 사용자 요청: "난사 후에는 무조건 모든 탄 사라지고, 재장전을
    /// 해" + "과열로 인해 재장전 시간이 2배로") — 그 외엔(계속 비활성이거나 계속
    /// 활성이면) 아무 일도 안 한다.
    ///
    /// 버그 수정(2026-08-14, "난사 실행시 자꾸 탄환 한 개가 소진된 채로 시작해"):
    /// "산탄 난사" 콤보 자체가 좌클릭 단일 노트 4번(WeaponSheetMusicLibrary의
    /// shotgun_spray 악보)으로 완성되는데, 좌클릭은 판정과 무관하게 항상 진짜
    /// 한 발을 쏜다(PlayerCombat.OnBasicAttackPressed) — 즉 콤보를 "완성시키는"
    /// 마지막 클릭 자체가 진짜 탄약을 소비한다. ActivateShotgunSpray의 1회성
    /// RefillInstantly는 그 마디가 끝나는 시점(콤보 판정 시점)에만 채워주므로,
    /// 마지막 입력 클릭과 마디 판정 사이의 짧은 틈, 혹은 난사 도중의 수동 클릭이
    /// 탄약을 깎아 "시작하자마자 1개 모자란" 것처럼 보이게 했다. 이제 난사가
    /// 활성인 동안은 매 프레임 탄창을 강제로 가득 채워서 그 틈 자체를 없앤다 —
    /// "난사 중엔 항상 풀탄창"이 구조적으로 보장된다.</summary>
    public void Tick(double nowSeconds)
    {
        bool sprayActive = _buffs.CurrentTier(ShotgunSprayId, nowSeconds) > 0;
        if (sprayActive)
            _shotgunAmmo.RefillInstantly();

        if (_shotgunSprayWasActive && !sprayActive)
            _shotgunAmmo.ForceEmptyAndReload(nowSeconds, ShotgunOverheatReloadMultiplier);
        _shotgunSprayWasActive = sprayActive;

        if (!sprayActive)
            return;
        if (nowSeconds < _shotgunSprayNextFireAtSeconds)
            return;

        _shotgunSprayNextFireAtSeconds = nowSeconds + ShotgunSprayIntervalSeconds;
        AutoFireShotgunSprayShot();
    }

    /// <summary>R키(또는 탄 소진 자동 트리거)로 재장전을 요청 — 지금은 산탄총만
    /// 반응한다(다른 무기는 탄약 시스템이 없어 조용히 무시). 이미 재장전 중이거나
    /// 탄창이 가득 찼으면 AmmoMagazine.StartReload가 알아서 아무 일도 안 한다.</summary>
    public void RequestReload(string weaponId)
    {
        if (!_gameManager.TryGetWeapon(weaponId, out WeaponDefinition weapon))
            return;
        if (weapon.Kind == WeaponKind.Shotgun)
            _shotgunAmmo.StartReload(_conductor.SongPositionSeconds);
    }

    /// <summary>좌클릭 기본 공격(단일 노트) — 장착 무기 종류별로 실제 발사 로직을
    /// 나눈다. 지금은 산탄총만 실질 구현이고(2026-08-14), 나머지는 틀만 잡아둔
    /// 상태(TODO 로그만 찍고 아무 것도 스폰하지 않음) — WeaponDefinition.Kind가
    /// 늘어나도 이 switch 하나만 채우면 되게 해뒀다.
    ///
    /// grade는 판정 등급(Perfect/Great/Miss) — 2026-08-14 사용자 요청으로
    /// "판정에 상관없이 아무때나 눌러도 발사"하게 바뀌면서, Miss라도 항상 이 메서드가
    /// 호출된다. 대신 DamageCalculator.GradeDamageMultiplier로 판정에 가까울수록
    /// 데미지가 커지게 해서 정확도가 여전히 의미 있게 남는다.</summary>
    public void FireBasicAttack(string weaponId, InputGrade grade)
    {
        if (!_gameManager.TryGetWeapon(weaponId, out WeaponDefinition weapon))
            return;

        switch (weapon.Kind)
        {
            case WeaponKind.Shotgun:
                FireShotgun(weapon, DamageCalculator.WeaponPelletDamage(weapon, grade), weapon.PelletCount);
                break;
            default:
                GD.Print($"[SkillCaster] {weapon.DisplayName} 기본 공격 — 아직 구현되지 않음(TODO)");
                break;
        }
    }

    /// <summary>우클릭 차지 공격(롱노트) — 기본 공격과 같은 Kind별 분기지만, 산탄총은
    /// ChargePelletCountMultiplier로 펠릿이 더 많이 나가고, 데미지는 고정 배율이
    /// 아니라 실제로 누르고 있던 시간(heldSeconds)에 비례해서 커진다
    /// (DamageCalculator.ChargeDamageScale, 2026-08-14 사용자 요청). grade 처리는
    /// FireBasicAttack과 동일 — Miss라도 발사는 되고 데미지만 줄어든다.</summary>
    public void FireChargeAttack(string weaponId, InputGrade grade, double heldSeconds)
    {
        if (!_gameManager.TryGetWeapon(weaponId, out WeaponDefinition weapon))
            return;

        switch (weapon.Kind)
        {
            case WeaponKind.Shotgun:
                double fullChargeSeconds = _conductor.SecondsPerBeat * ShotgunFullChargeBeats;
                FireShotgun(weapon,
                    DamageCalculator.WeaponChargePelletDamage(weapon, grade, heldSeconds, fullChargeSeconds),
                    DamageCalculator.WeaponChargePelletCount(weapon));
                break;
            default:
                GD.Print($"[SkillCaster] {weapon.DisplayName} 차지 공격 — 아직 구현되지 않음(TODO)");
                break;
        }
    }

    /// <summary>산탄총 한 발 발사(기본/차지/지뢰탄 공통 진입점) — 탄약을 먼저
    /// 소비하고(재장전 중/탄 없음이면 조용히 아무 것도 안 나감 — PlayerCombat이
    /// 이미 입력 단계에서 막아두지만 여기서도 한 번 더 방어), "산탄 강화" 배율을
    /// 곱한 뒤, "지뢰탄" 콤보로 다음 한 발이 충전돼 있으면 그 충전을 소비해서
    /// 일반 펠릿 대신 산탄 지뢰를 뿌린다.
    ///
    /// 산탄 강화 배율은 반드시 여기, 이 한 곳에서만 곱한다(2026-08-14 사용자 요청:
    /// "산탄 강화는 모든 스킬, 모든 탄에 적용되어야 함") — 예전엔 FireBasicAttack/
    /// FireChargeAttack 호출부 두 곳에서 각자 곱했는데, 그러면 나중에 새 발사
    /// 경로(예: 다른 콤보로 충전되는 특수탄)가 추가될 때 깜빡하고 안 곱할 위험이
    /// 있다 — 모든 발사가 반드시 이 메서드를 거치므로 여기 한 곳으로 모아두면
    /// 구조적으로 빠뜨릴 수 없다.</summary>
    private void FireShotgun(WeaponDefinition weapon, double damagePerPellet, int pelletCount)
    {
        if (!_shotgunAmmo.TryConsume(_conductor.SongPositionSeconds))
            return;

        double boosted = damagePerPellet * DamageCalculator.ShotgunBoostMultiplier(ShotgunBoostTier);

        if (_shotgunMineCharged)
        {
            _shotgunMineCharged = false;
            // pelletCount를 그대로 넘겨서(기본 공격이면 weapon.PelletCount, 차지
            // 공격이면 ChargePelletCountMultiplier가 이미 곱해진 값) 지뢰탄이 차지
            // 보너스 위에 자기 배율을 곱하게 한다(2026-08-14 사용자 요청: "충전된
            // 지뢰탄도 차지에 의한 영향을 받아야 해").
            FireShotgunMines(weapon, boosted, pelletCount);
            return;
        }

        FireShotgunPellets(weapon, boosted, pelletCount);
    }

    /// <summary>산탄총 발사 — 카메라 정면 기준 SpreadDegrees 원뿔 안에 무작위 방향으로
    /// pelletCount개의 Projectile을 동시에 뿌린다. 펠릿 하나하나는 기존 원소 투사체
    /// (Projectile)를 그대로 재사용(이동/충돌/데미지 로직 변경 없음) — Configure의
    /// elementId 자리에 무기 ID를 그대로 태워서 색 표시(ElementColor.For)와
    /// IDamageable.TakeDamage에 동일하게 흘려보낸다.</summary>
    private void FireShotgunPellets(WeaponDefinition weapon, double damagePerPellet, int pelletCount, bool burning = false)
    {
        _controller.Shake(ShotgunFireShakeTrauma);

        var camera = _controller.Camera;
        Vector3 forward = -camera.GlobalTransform.Basis.Z;
        Vector3 spawnPosition = camera.GlobalPosition + forward * _muzzleOffset;

        for (int i = 0; i < pelletCount; i++)
        {
            Vector3 direction = RandomSpreadDirection(forward, weapon.SpreadDegrees);

            var pellet = _projectileScene.Instantiate<Projectile>();
            pellet.Configure(direction, damagePerPellet, weapon.Id, burning);
            // GlobalPosition은 트리에 들어간 뒤에 설정해야 함 — Godot 4에서 트리 밖 노드에
            // GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨.
            _controller.GetTree().CurrentScene.AddChild(pellet);
            pellet.GlobalPosition = spawnPosition;
        }

        GD.Print($"[SkillCaster] {weapon.DisplayName} 발사! (펠릿 {pelletCount}개, 발당 {damagePerPellet:0.#})");
    }

    /// <summary>"지뢰탄" 콤보로 충전된 한 발 — 일반 펠릿보다 스프레드가 넓고
    /// (ShotgunMineSpreadMultiplier) 개수도 많고(ShotgunMinePelletCountMultiplier)
    /// 개당 데미지도 더 세다(ShotgunMineDamageMultiplier, 2026-08-14 사용자 요청).
    /// basePelletCount는 FireShotgun이 넘겨준, 기본/차지 공격에 따라 이미 정해진
    /// 펠릿 수(차지면 ChargePelletCountMultiplier가 곱해진 값) — 그 위에 지뢰
    /// 배율을 곱하므로 차지로 쏜 지뢰탄은 두 보너스가 함께 반영된다(2026-08-14
    /// 사용자 요청: "충전된 지뢰탄도 차지에 의한 영향을 받아야 해"). 펠릿 각각은
    /// ShotgunMine — 적을 직접 맞히면 즉시 터지고, 빗나가면 그 자리에 착지해
    /// 잠깐 뒤 무장되는 근접신관 지뢰가 된다.
    ///
    /// (2026-08-14 재수정: "기존의 바닥을 볼수록 지뢰탄 더 퍼지는거 없애줘" —
    /// 바닥을 겨눌 때 스프레드가 추가로 넓어지던 동작을 제거하고, 조준 각도와
    /// 무관하게 항상 같은 스프레드로 나가도록 되돌렸다.)</summary>
    private void FireShotgunMines(WeaponDefinition weapon, double damagePerPellet, int basePelletCount)
    {
        _controller.Shake(ShotgunFireShakeTrauma);

        var camera = _controller.Camera;
        Vector3 forward = -camera.GlobalTransform.Basis.Z;
        Vector3 spawnPosition = camera.GlobalPosition + forward * _muzzleOffset;

        int pelletCount = Mathf.Max(1, Mathf.RoundToInt(basePelletCount * ShotgunMinePelletCountMultiplier));
        double spreadDegrees = weapon.SpreadDegrees * ShotgunMineSpreadMultiplier;
        double mineDamage = damagePerPellet * ShotgunMineDamageMultiplier;

        for (int i = 0; i < pelletCount; i++)
        {
            Vector3 direction = RandomSpreadDirection(forward, spreadDegrees);

            var mine = _shotgunMineScene.Instantiate<ShotgunMine>();
            mine.Configure(direction, mineDamage, weapon.Id);
            _controller.GetTree().CurrentScene.AddChild(mine);
            mine.GlobalPosition = spawnPosition;
        }

        GD.Print($"[SkillCaster] 산탄 지뢰 발사! (지뢰 {pelletCount}개, 개당 {mineDamage:0.#})");
    }

    /// <summary>forward를 중심으로 한 반각 spreadDegrees짜리 원뿔 안 무작위 방향.
    /// spreadDegrees가 0 이하면(레이저/저격 등 향후 무기) 그냥 forward 그대로.</summary>
    private static Vector3 RandomSpreadDirection(Vector3 forward, double spreadDegrees)
    {
        if (spreadDegrees <= 0.0)
            return forward;

        Vector3 right = forward.Cross(Vector3.Up).Normalized();
        if (right.LengthSquared() < 0.0001f)
            right = Vector3.Right;
        Vector3 up = right.Cross(forward).Normalized();

        float maxAngle = Mathf.DegToRad((float)spreadDegrees);
        float angle = (float)GD.RandRange(0.0, maxAngle);
        float rotation = (float)GD.RandRange(0.0, Mathf.Tau);

        Vector3 offset = (right * Mathf.Cos(rotation) + up * Mathf.Sin(rotation)) * Mathf.Sin(angle);
        Vector3 direction = forward * Mathf.Cos(angle) + offset;
        return direction.Normalized();
    }

    public void TriggerSkill(string skillId)
    {
        switch (skillId)
        {
            case "fire_tornado":
                SpawnFireTornado();
                break;
            case "fire_aura":
                SpawnFireAura();
                break;
            case "fire_laser":
                SpawnFireLaser();
                break;
            case ShotgunBoostId:
                ActivateShotgunBoost();
                break;
            case ShotgunMineId:
                ChargeShotgunMine();
                break;
            case ShotgunSprayId:
                ActivateShotgunSpray();
                break;
            case ShotgunImpactId:
                ActivateShotgunImpact();
                break;
        }
    }

    /// <summary>산탄총 콤보 스킬 "산탄 강화" — 재발동할 때마다(지속시간 7초 안에
    /// WeaponSheetMusicLibrary의 shotgun_boost 악보를 다시 맞추면) 단계가 1→2→3으로
    /// 오르고 지속시간이 다시 7초로 갱신된다(BuffTracker.Trigger). 이미 3단계면
    /// 더 오르지 않고 지속시간만 갱신된다. 데미지 배율은 여기서 적용하지 않는다 —
    /// FireBasicAttack/FireChargeAttack이 매 발사 시점에 ShotgunBoostTier를 직접
    /// 조회해서 적용하므로, 여기서는 상태(단계/만료 시각)만 갱신한다. Trigger
    /// 직후라야 새로 오른 단계를 알 수 있어서, 라벨("1강"/"2강"/"3강",
    /// 2026-08-14 재수정: "S1" 형식에서 변경)은 그 다음에 짓는다.</summary>
    private void ActivateShotgunBoost()
    {
        _buffs.Trigger(ShotgunBoostId, ShotgunBoostMaxTier, ShotgunBoostDurationSeconds, _conductor.SongPositionSeconds);
        _buffs.SetLabel(ShotgunBoostId, $"{ShotgunBoostTier}강");
        GD.Print($"[SkillCaster] 산탄 강화 발동! {ShotgunBoostTier}단계 ({ShotgunBoostDurationSeconds:0}초)");
    }

    /// <summary>산탄총 콤보 스킬 "지뢰탄" — 발동 즉시 뭔가 나가지 않는다. 대신
    /// 다음 한 발(FireShotgun)을 산탄 지뢰로 충전해둔다. 이미 충전돼 있으면
    /// 그냥 유지(중복 충전으로 쌓이지 않음).</summary>
    private void ChargeShotgunMine()
    {
        _shotgunMineCharged = true;
        GD.Print("[SkillCaster] 지뢰탄 충전! 다음 한 발이 산탄 지뢰로 나갑니다.");
    }

    /// <summary>산탄총 콤보 스킬 "산탄 난사" — 발동 즉시 탄창을 최대로 채우고
    /// (AmmoMagazine.RefillInstantly), ShotgunSprayDurationSeconds(3초) 동안 Tick()이
    /// 0.15초마다 자동으로 일반탄을 쏘게 하는 버프를 건다. 첫 발은 다음 프레임
    /// Tick() 호출 때 바로 나가도록 _shotgunSprayNextFireAtSeconds를 지금 시각으로
    /// 맞춘다(대기 없이 즉발). 버프 바 아이콘 문구는 항상 "난사" 고정(2026-08-14
    /// 사용자 요청).</summary>
    private void ActivateShotgunSpray()
    {
        _buffs.Trigger(ShotgunSprayId, ShotgunSprayMaxTier, ShotgunSprayDurationSeconds, _conductor.SongPositionSeconds);
        _buffs.SetLabel(ShotgunSprayId, ShotgunSprayLabel);
        _shotgunAmmo.RefillInstantly();
        _shotgunSprayNextFireAtSeconds = _conductor.SongPositionSeconds;
        GD.Print($"[SkillCaster] 산탄 난사 발동! 탄창 완충 + {ShotgunSprayDurationSeconds:0}초간 자동 연사.");
    }

    /// <summary>산탄 난사 버프 중 자동으로 나가는 한 발 — 항상 일반탄(지뢰탄 충전
    /// 무시)이고, 판정은 항상 Perfect로 고정, 탄약은 소모하지 않는다(모두 사용자
    /// 지정). 시각적으로는 "불타오르는" 이펙트로 플레이어가 직접 쏜 탄과 구분되게
    /// 한다(Projectile.Configure의 burning 플래그).</summary>
    private void AutoFireShotgunSprayShot()
    {
        if (!_gameManager.TryGetWeapon("shotgun", out WeaponDefinition weapon))
            return;

        double boosted = DamageCalculator.WeaponPelletDamage(weapon, InputGrade.Perfect)
            * DamageCalculator.ShotgunBoostMultiplier(ShotgunBoostTier);
        FireShotgunPellets(weapon, boosted, weapon.PelletCount, burning: true);
    }

    /// <summary>산탄총 콤보 스킬 "충격탄" — 바라보는 방향으로 일반탄 한 발을 쏘고
    /// (FireShotgunPellets 직접 호출, AutoFireShotgunSprayShot과 동일하게 탄약
    /// 소모 없이 판정 고정 Perfect), 그 반동으로 정확히 반대 방향으로 튕겨나간다
    /// (FpsController.LaunchImpact). "바라보는 방향"은 발사 순간의 카메라 정면을
    /// 기준으로 한 번만 계산 — 비행 중 시점을 돌려도 이미 정해진 궤적은 안
    /// 바뀐다(사용자 지정: "바라보는 방향과 반대 방향으로 날아감"). 발사와 동시에
    /// 플레이어 발밑에서 충격파가 퍼지는 이펙트(ShockwaveEffect)를 스폰하고
    /// (2026-08-14 사용자 요청: "발사시 충격파가 퍼지는 이펙트 만들어줘"), 그
    /// 반경 안 "monster" 그룹 전부에 고정 데미지(ShotgunImpactShockwaveDamage)를
    /// 주면서 충격파 중심(플레이어 위치)으로 끌어당긴다(재수정: "충격파에 조금의
    /// 데미지와 함께, 충격파 크기만큼의 범위의 몹을 중앙으로 모으는 효과").</summary>
    private void ActivateShotgunImpact()
    {
        if (!_gameManager.TryGetWeapon("shotgun", out WeaponDefinition weapon))
            return;

        var camera = _controller.Camera;
        Vector3 forward = -camera.GlobalTransform.Basis.Z;

        double boosted = DamageCalculator.WeaponPelletDamage(weapon, InputGrade.Perfect)
            * DamageCalculator.ShotgunBoostMultiplier(ShotgunBoostTier);
        FireShotgunPellets(weapon, boosted, weapon.PelletCount);

        _controller.LaunchImpact(-forward * ShotgunImpactLaunchSpeed);

        Vector3 shockwaveCenter = _controller.GlobalPosition;
        ShockwaveEffectSpawner.Spawn(_controller, shockwaveCenter, ShotgunImpactShockwaveRadius);
        ApplyShockwavePull(shockwaveCenter, weapon.Id);

        GD.Print("[SkillCaster] 충격탄 발동! 반동으로 튕겨나갑니다.");
    }

    /// <summary>충격파 반경 안 "monster" 그룹 전부에 고정 데미지를 주고
    /// (Enemy.TakeDamage) 충격파 중심으로 끌어당긴다(Enemy.Pull).</summary>
    private void ApplyShockwavePull(Vector3 center, string weaponId)
    {
        foreach (Node node in _controller.GetTree().GetNodesInGroup("monster"))
        {
            if (node is not Node3D body)
                continue;
            if (body.GlobalPosition.DistanceTo(center) > ShotgunImpactShockwaveRadius)
                continue;

            if (body is IDamageable damageable)
                damageable.TakeDamage(ShotgunImpactShockwaveDamage, weaponId);
            if (body is Enemy enemy)
                enemy.Pull(center, ShotgunImpactPullSpeed);
        }
    }

    /// <summary>조준선이 바닥과 맞닿는 지점을 레이캐스트로 찾아 그 자리에
    /// FireTornado를 스폰한다. 바닥을 못 찾으면(허공을 조준 중) 정면 5m 지점에
    /// 대신 스폰 — 스킬 자체가 취소되지 않도록 하는 폴백.</summary>
    private void SpawnFireTornado()
    {
        if (!_gameManager.TryGetElement("fire", out var fire) || !_gameManager.TryGetElement("wind", out var wind))
            return;

        var camera = _controller.Camera;
        Vector3 origin = camera.GlobalPosition;
        Vector3 direction = -camera.GlobalTransform.Basis.Z;

        var spaceState = _controller.GetWorld3D().DirectSpaceState;
        var query = PhysicsRayQueryParameters3D.Create(origin, origin + direction * _fireTornadoMaxRange);
        query.Exclude = new Godot.Collections.Array<Rid> { _controller.GetRid() };
        var hit = spaceState.IntersectRay(query);

        Vector3 spawnPosition = hit.Count > 0
            ? hit["position"].AsVector3()
            : origin + direction * 5f;

        double tickDamage = DamageCalculator.DualElementDamage(fire, wind);

        var tornado = _fireTornadoScene.Instantiate<FireTornado>();
        tornado.Configure(tickDamage, "fire");
        _controller.GetTree().CurrentScene.AddChild(tornado);
        tornado.GlobalPosition = spawnPosition;

        GD.Print("[SkillCaster] 화염 토네이도 발동!");
    }

    /// <summary>플레이어 몸에 직접 자식으로 붙여서 스폰 — 씬 트리를 통해 이동을
    /// 그대로 따라가므로 매 프레임 위치를 갱신해줄 필요가 없다.</summary>
    private void SpawnFireAura()
    {
        if (!_gameManager.TryGetElement("fire", out var fire) || !_gameManager.TryGetElement("wind", out var wind))
            return;

        double tickDamage = DamageCalculator.DualElementDamage(fire, wind);

        var aura = _fireAuraScene.Instantiate<FireAura>();
        aura.Configure(tickDamage, "fire");
        _controller.AddChild(aura);
        aura.Position = Vector3.Zero;

        GD.Print("[SkillCaster] 불꽃 오라 발동!");
    }

    /// <summary>몸(FpsController)이 아니라 카메라의 자식으로 붙인다 — 몸 회전은
    /// 마우스 좌우(Y축)만 따라가지만, 카메라는 상하 회전(피치)까지 갖고 있어서
    /// (FpsController.Camera.RotateX) 이렇게 붙여야 레이저가 조준선(크로스헤어)을
    /// 그대로 따라 자유롭게(좌우뿐 아니라 위아래로도) 움직인다. 씬 트리를 통해
    /// 위치/회전을 전부 상속받으므로 별도 자전 로직은 여전히 필요 없다 — 시전 후
    /// 조준을 돌리면 정면(-Z) 방향으로 긴 막대가 그 방향을 그대로 따라 휩쓴다
    /// (fire_laser.tscn 참고, 끝단에 사거리를 보여주는 마커가 달려 있다).</summary>
    private void SpawnFireLaser()
    {
        if (!_gameManager.TryGetElement("fire", out var fire) || !_gameManager.TryGetElement("wind", out var wind))
            return;

        double tickDamage = DamageCalculator.DualElementDamage(fire, wind);

        var laser = _fireLaserScene.Instantiate<FireLaser>();
        laser.Configure(tickDamage, "fire");
        _controller.Camera.AddChild(laser);
        laser.Position = LaserMuzzleOffset;

        GD.Print("[SkillCaster] 불 레이저 발동!");
    }
}
