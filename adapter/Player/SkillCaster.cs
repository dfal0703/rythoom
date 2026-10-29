using System.Collections.Generic;
using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Core.Combat;
using Rythoom.Core.Items;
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
    private readonly PackedScene _shotgunMineScene;
    private readonly Node3D _muzzlePoint;

    /// <summary>산탄총 콤보 스킬 "산탄 강화"(shotgun_boost) — 지속시간 9초짜리 데미지
    /// 버프. 기본은 재발동해도 1단계 그대로 지속시간만 갱신되는 단일 갱신형이고,
    /// 스킬 강화(GameManager.SkillEnhancements)를 하면 강화 한 번마다 재발동으로
    /// 중첩되는 최대 단계가 1씩 늘어난다(DamageCalculator.ShotgunBoostMaxTier). 실제
    /// 데미지 배율은 DamageCalculator.ShotgunBoostMultiplier가 갖고 있고, 여기서는
    /// "지금 몇 단계인지"만 추적한다(ActivateShotgunBoost/ShotgunBoostTier). 버프
    /// 바 아이콘 문구는 "1강"/"2강"/"3강".
    ///
    /// _buffs(BuffTracker)는 산탄 강화 하나만 있는 지금도 범용 버프 시스템이다 —
    /// 다른 무기/스킬이 나중에 또 다른 버프를 Trigger해도 이 클래스나 BuffBar UI를
    /// 손댈 필요 없이 슬롯이 하나 더 늘어난다.</summary>
    private const string ShotgunBoostId = "shotgun_boost";
    private const double ShotgunBoostDurationSeconds = 9.0;
    private readonly BuffTracker _buffs = new();

    /// <summary>산탄총 발사 시 화면 흔들림 세기 — FpsController.Shake는 감쇠에
    /// 트라우마 제곱을 쓰므로 값이 너무 작으면 거의 안 보인다. 산탄총이 실제로
    /// 뭔가를 쏘는 두 지점(FireShotgunPellets/FireShotgunMines, 기본/차지/난사
    /// 자동발사/충격탄 반동샷 전부 이 둘을 거침)에서 한 번씩 호출한다. 다른
    /// 무기(레이저/저격/근접)는 아직 이 발사 경로를 안 쓰므로 흔들리지 않는다.</summary>
    private const float ShotgunFireShakeTrauma = 0.8f;

    /// <summary>더블배럴 구조상 한 번의 삽탄 동작으로 채워지는 발 수 — 재장전 시작
    /// 시점의 잔탄 부족분(missing = MaxAmmo - Ammo)을 이 값으로 올림 나눗셈한 것이
    /// 이번 재장전에서 반복할 삽탄 사이클 수(ShotgunReloadCyclesTotal)다. 홀수
    /// 부족분은 무시하고 사이클 하나를 더 채운다.</summary>
    private const int ShotgunPelletsPerReloadCycle = 2;

    /// <summary>재장전 열기/닫기/펌프 세 동작 각각이 차지하는 절대 시간(초) —
    /// 전부 weapon.tres와 무관한 고정 상수라서(삽탄 사이클과 같은 이유), 잔탄
    /// 부족분·과열 여부와 무관하게 열기/닫기는 항상 이 값 그대로다. 펌프만
    /// 예외 — ShotgunReloadTotalSeconds에서 열기/삽탄/닫기의 고정 시간을 뺀
    /// 나머지를 전부 가져가므로, 과열로 총 시간이 늘어나면 이 값보다 오래
    /// 걸린다(횟수가 아니라 재생 시간이 늘어남). PumpBaselineSeconds는 평소
    /// (과열 아닐 때) 펌프 재생 시간과 정확히 같다.</summary>
    private const double ShotgunReloadOpenBaselineSeconds = 0.3;
    private const double ShotgunReloadCloseBaselineSeconds = 0.25;
    private const double ShotgunReloadPumpBaselineTime = 0.38;

    /// <summary>삽탄 사이클 한 번(손을 약실로 뻗어 셸 두 발을 밀어넣고 빼는 동작)이
    /// 걸리는 절대 시간(초) — 잔탄 부족분/최대 탄약과 무관하게 항상 이 값 그대로라
    /// 재장전마다 삽탄 애니메이션 속도가 똑같다. 총 재장전 시간(아래 생성자의
    /// shotgunFullReloadSeconds)이 사이클 수에 비례해서 늘어나는 쪽이다.</summary>
    private const double ShotgunReloadPerCycleSeconds = 0.3;

    /// <summary>총구(MuzzlePoint)가 화면 오른쪽에 치우쳐 있어서, 펠릿이 카메라 정면과
    /// 평행하게만 나가면 조준선(화면 중앙)보다 계속 오른쪽으로 치우쳐 보인다. 실제
    /// FPS들이 쓰는 "수렴 거리" 트릭 — 이 거리에서 카메라 정면 조준점을 향하는
    /// 방향으로 쏘면, 그 거리 근방에서는 조준선과 정확히 일치하고 더 가깝거나 먼
    /// 거리에서만 아주 미세하게 어긋난다.</summary>
    private const float MuzzleConvergenceDistance = 18f;

    private const string ShotgunMineId = "shotgun_mine";
    /// <summary>"지뢰탄" 콤보로 충전된 한 발의 스프레드/펠릿 수 배율 — 일반탄
    /// 대비 스프레드 5.5배, 펠릿 수 3배. 펠릿 수는 FireShotgun이 넘겨준
    /// pelletCount(기본 공격이면 weapon.PelletCount, 차지 공격이면 이미
    /// ChargePelletCountMultiplier가 곱해진 값) 위에 곱해지므로, 차지로 쏜
    /// 지뢰탄은 차지 보너스와 지뢰 보너스가 함께 반영된다.</summary>
    private const double ShotgunMineSpreadMultiplier = 5.5;
    private const double ShotgunMinePelletCountMultiplier = 3.0;
    /// <summary>지뢰 하나가 실제로 터질 때의 데미지 배율 — 일반 펠릿과 같은 기본
    /// 공식(FireShotgun이 넘겨준 boosted damagePerPellet, 즉 판정/차지/산탄 강화가
    /// 이미 반영된 값) 위에 한 번 더 곱한다.</summary>
    private const double ShotgunMineDamageMultiplier = 2.0;

    /// <summary>차지 데미지가 최대 배율(weapon.ChargeDamageMultiplier)에 도달하는
    /// 데 걸리는 시간 — 무기 BPM 기준 2박(secondsPerBeat*2)만큼 누르면 꽉 찬다
    /// (DamageCalculator.ChargeDamageScale 참고).</summary>
    private const double ShotgunFullChargeBeats = 2.0;

    /// <summary>차지를 끝까지(fullChargeSeconds) 채웠을 때 총 모델 반동에 추가로
    /// 곱해지는 배율 — 1(안 채움)~1+이 값(꽉 채움) 사이로 선형 보간된다.
    /// FpsController.WeaponFired로 전달돼 ShotgunViewModel의 반동 킥 크기를
    /// 키운다(화면 흔들림 자체는 안 변함).</summary>
    private const float ChargeRecoilExtraMultiplier = 1.0f;

    /// <summary>차지를 끝까지 채웠을 때 총구 화염(MuzzleFlashEffect) 크기에 추가로
    /// 곱해지는 배율 — 반동과 같은 chargeRatio(0~1)로 선형 보간되지만 별도 상수라
    /// 반동과 독립적으로 "더 돋보이는" 정도를 조절할 수 있다.</summary>
    private const float ChargeMuzzleFlashExtraMultiplier = 1.8f;

    /// <summary>산탄 난사 중 자동 발사되는 한 발의 총구 화염 크기 배율 — 빠르게
    /// 연사되는 만큼 한 발 한 발이 확실히 눈에 띄어야 "난사 중"임이 강조된다.
    /// 화면 흔들림/반동에는 영향을 주지 않는다(0.15초 간격으로 계속 흔들리면
    /// 산만해지므로 AutoFireShotgunSprayShot은 recoilStrength를 그대로 기본값
    /// 1로 둔다).</summary>
    private const float ShotgunSprayMuzzleFlashScale = 2.2f;

    /// <summary>산탄총 콤보 스킬 "산탄 난사"(shotgun_spray) — 발동 즉시 탄창이
    /// 최대로 채워지고, 3초 동안 일정 간격(SkillEnhancementEffects.SprayIntervalSeconds)마다
    /// 자동으로 일반탄이 나간다(판정 고정 Perfect, 탄약 소모 없음). MaxTier=1이라 재발동해도
    /// 단계는 그대로고 지속시간/탄창 완충만 갱신된다(BuffTracker 재사용 — 산탄
    /// 강화와 같은 인프라, 여긴 그냥 단일 단계 버프로만 쓴다). 버프 바 아이콘
    /// 문구는 항상 "난사" 고정(BuffTracker.SetLabel).
    ///
    /// 대가로 난사가 끝나면 탄창이 비고 "과열" 재장전이 걸린다(배율은
    /// SkillEnhancementEffects.SprayOverheatReloadMultiplier) — Tick()의 활성→비활성
    /// 전환 처리 참고. 연사 간격과 과열 배율은 스킬 강화 횟수에 따라 달라진다.</summary>
    private const string ShotgunSprayId = "shotgun_spray";
    private const string ShotgunSprayLabel = "난사";
    private const int ShotgunSprayMaxTier = 1;
    private const double ShotgunSprayDurationSeconds = 3.0;

    /// <summary>산탄총 콤보 스킬 "충격탄"(shotgun_impact) — 바라보는 방향으로
    /// 일반탄을 한 발 쏘고, 그 반동으로 반대 방향으로 튕겨나간다. 발사 자체는
    /// AutoFireShotgunSprayShot과 같은 방식(판정 고정 Perfect, 탄약 소모 없음,
    /// 산탄 강화 배율은 그대로 적용) — 탄창 상태와 무관하게 항상 나가야 이동기로서
    /// 신뢰할 수 있기 때문. 비행/무적/몬스터 충돌 무시는 FpsController.LaunchImpact가
    /// 맡는다(ImpactFlightSeconds 동안 지속).</summary>
    private const string ShotgunImpactId = "shotgun_impact";

    /// <summary>반동으로 튕겨나가는 속도(m/s) — FpsController.MoveSpeed(6)보다
    /// 훨씬 커야 "공중 점프 잡기술"로 쓸 만한 높이/거리가 나온다. 너무 세면 맵
    /// 밖으로 날아갈 수 있으니 주의.</summary>
    private const float ShotgunImpactLaunchSpeed = 18f;

    /// <summary>충격탄을 쏘는 순간부터 플레이어가 무적인 시간(초) — 튕겨나가는 동안(ImpactFlightSeconds)과 끌려온
    /// 몬스터에서 벗어나는 짧은 시간을 덮는다.</summary>
    private const double ShotgunImpactInvulnerableSeconds = 1.0;

    /// <summary>발사 순간 플레이어 위치에 퍼지는 충격파 이펙트(ShockwaveEffect)의
    /// 최종 반경(m).</summary>
    private const float ShotgunImpactShockwaveRadius = 5f;

    /// <summary>충격파가 반경 안 몬스터에게 주는 데미지 — 판정/차지/산탄 강화와
    /// 무관한 고정값. 반경 안 몬스터를 충격파 중심(플레이어 위치)으로 끌어당기는
    /// 효과(Enemy.Pull)도 데미지와 함께 건다.</summary>
    private const double ShotgunImpactShockwaveDamage = 2.0;

    /// <summary>충격파에 끌려오는 몬스터의 이동 속도(m/s) — PullDuration(Enemy.cs,
    /// 0.5초) 동안 이 속도로 충격파 중심을 향해 끌려온다.</summary>
    private const float ShotgunImpactPullSpeed = 26f;

    /// <summary>다음 자동 연사가 나갈 시각(Conductor.SongPositionSeconds 기준) —
    /// Tick()이 매 프레임 이 시각을 지났는지만 확인한다.</summary>
    private double _shotgunSprayNextFireAtSeconds = double.PositiveInfinity;

    /// <summary>직전 프레임에 산탄 난사가 활성 상태였는지 — Tick()이 "활성→비활성"
    /// 전환 순간을 딱 한 번 잡아서 탄창을 강제로 비우고 재장전을 걸 때 쓴다.</summary>
    private bool _shotgunSprayWasActive;

    /// <summary>산탄총 전용 탄창(잔탄은 shotgun.tres의 MaxAmmo, 재장전 시간은
    /// ShotgunReloadOpenBaselineSeconds 등 이 클래스의 고정 상수 조합으로 계산 —
    /// 아래 생성자 참고). 다른 무기는 MaxAmmo가 0이라 이 필드를 안 쓴다
    /// (FireBasicAttack/FireChargeAttack의 WeaponKind.Shotgun 분기에서만 소비).</summary>
    private readonly AmmoMagazine _shotgunAmmo;

    /// <summary>산탄총 콤보 스킬 "지뢰탄"(shotgun_mine) — 발동해도 그 자리에서
    /// 뭔가 나가지 않는다. 대신 "다음 한 발"을 산탄 지뢰로 충전해두고(이 플래그),
    /// 그다음 좌/우클릭 발사(FireShotgun)에서 한 번만 소비된다. 재장전을 거쳐도
    /// (탄만 채워질 뿐) 유지된다 — 탄약과는 독립된 상태라서.</summary>
    private bool _shotgunMineCharged;

    public SkillCaster(FpsController controller, GameManager gameManager, Conductor conductor,
        PackedScene projectileScene, PackedScene shotgunMineScene, Node3D muzzlePoint)
    {
        _controller = controller;
        _gameManager = gameManager;
        _conductor = conductor;
        _projectileScene = projectileScene;
        _shotgunMineScene = shotgunMineScene;
        _muzzlePoint = muzzlePoint;

        int shotgunMaxAmmo = _gameManager.TryGetWeapon("shotgun", out WeaponDefinition shotgunDef)
            ? shotgunDef.MaxAmmo
            : 10; // 리소스 로드 실패 시 안전망 기본값.

        _shotgunBaseMaxAmmo = shotgunMaxAmmo;

        // AmmoMagazine 생성자의 기본 reloadSeconds는 "완전히 빈 탄창"(=최대 사이클 수)
        // 기준 총 재장전 시간이어야 한다 — 그래야 탄 소진 자동 트리거(TryConsume, 항상
        // 완전히 빈 상태에서 시작)가 RequestReload의 override 계산과 정확히 같은
        // 결과를 낸다(RequestReload 주석 참고).
        _shotgunAmmo = new AmmoMagazine(shotgunMaxAmmo, FullReloadSeconds(shotgunMaxAmmo));
    }

    private static int CeilDiv(int value, int divisor) => (value + divisor - 1) / divisor;

    /// <summary>탄창 기본 크기(shotgun.tres) — 아이템 "확장 탄창"이 여기에 더해진다.</summary>
    private int _shotgunBaseMaxAmmo;

    /// <summary>"확장 탄창" 아이템 단계에 맞춰 탄창 크기를 맞춘다 — 크기가 바뀔 때만 AmmoMagazine을 갱신하고, 기본
    /// 재장전 시간(빈 탄창을 다 채우는 시간)도 새 크기의 사이클 수로 다시 계산한다.</summary>
    private void SyncMagazineSize()
    {
        int desired = _shotgunBaseMaxAmmo
            + ItemEffects.MagazineBonus(_gameManager.Progression.Items.LevelOf(ItemKind.ShotgunMagazine));
        if (desired == _shotgunAmmo.MaxAmmo)
            return;

        _shotgunAmmo.SetMaxAmmo(desired, FullReloadSeconds(desired));
    }

    private static double FullReloadSeconds(int maxAmmo) =>
        ShotgunReloadOpenBaselineSeconds + ShotgunReloadCloseBaselineSeconds
        + ShotgunReloadPumpBaselineTime + CeilDiv(maxAmmo, ShotgunPelletsPerReloadCycle) * ShotgunReloadPerCycleSeconds;

    /// <summary>산탄총 전용 아이템 단계(탄속·퍼짐·개수)를 한 번에 읽는다.</summary>
    private (float SpeedMultiplier, double SpreadMultiplier, int PelletBonus) ShotgunItemModifiers()
    {
        var items = _gameManager.Progression.Items;
        return ((float)ItemEffects.BulletSpeedMultiplier(items.LevelOf(ItemKind.ShotgunBulletSpeed)),
            ItemEffects.SpreadMultiplier(items.LevelOf(ItemKind.ShotgunSpread)),
            ItemEffects.PelletBonus(items.LevelOf(ItemKind.ShotgunPellets)));
    }

    /// <summary>이 스킬을 이번 판에서 몇 번 강화했는지(SkillEnhancements) — 강화에 따라 달라지는
    /// 수치는 SkillEnhancementEffects에서 이 값으로 읽는다.</summary>
    private int EnhancementLevel(string skillId) => _gameManager.SkillEnhancements.LevelOf(skillId);

    /// <summary>이 스킬의 "피해 증가"(모든 강화를 끝낸 뒤 고르는 선택지)로 쌓인 피해 배율 — 없으면 1.</summary>
    private double SkillDamageMultiplier(string skillId) => _gameManager.SkillEnhancements.DamageMultiplierOf(skillId);

    /// <summary>개당 데미지에 "산탄 강화" 버프 배율을 곱한다 — 버프가 켜져 있을 때만 그 스킬의 "피해 증가"로 키운
    /// 만큼 배율이 더 커진다.</summary>
    private double WithShotgunBoost(double damagePerPellet)
    {
        double multiplier = DamageCalculator.ShotgunBoostMultiplier(ShotgunBoostTier);
        if (ShotgunBoostTier > 0)
            multiplier *= SkillDamageMultiplier(ShotgunBoostId);
        return damagePerPellet * multiplier;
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

    /// <summary>이번 재장전이 실제로 걸리는 총 시간(초) — 과열이면 그만큼 늘어난
    /// 최종값. ShotgunViewModel이 열기/삽탄/닫기 세 동작의 절대 시간(고정)을 이
    /// 값에서 역산하고, 남는 시간을 전부 톡톡 두드리기 구간과 마지막 펌프 구간에
    /// 배분한다 — 펌프는 반복 횟수(항상 1회) 대신 "재생 시간"이 늘어나 과열일수록
    /// 뻑뻑하게 천천히 당겨지는 것처럼 보인다.</summary>
    public double ShotgunReloadTotalSeconds => _shotgunAmmo.CurrentReloadDurationSeconds;

    /// <summary>이번 재장전에서 반복할 삽탄 사이클 수 — 재장전 시작 시점의 잔탄
    /// 부족분을 ShotgunPelletsPerReloadCycle로 올림 나눗셈한 값(홀수 부족분은
    /// 무시하고 사이클 하나를 더 채움). 재장전 중에는 Ammo가 완료 시점까지 그
    /// 시작 값 그대로 고정돼 있으므로 재장전 내내 안정적으로 같은 값을 낸다.
    /// ShotgunViewModel이 삽탄 애니메이션 반복 횟수를 여기 맞춘다.</summary>
    public int ShotgunReloadCyclesTotal => System.Math.Max(1, CeilDiv(_shotgunAmmo.MaxAmmo - _shotgunAmmo.Ammo, ShotgunPelletsPerReloadCycle));

    /// <summary>재장전 중 총열 열기/닫기 동작이 차지하는 고정 시간(초) — 삽탄
    /// 사이클 수·과열 여부와 무관하게 항상 이 값 그대로다.</summary>
    public double ShotgunReloadBreakOpenSeconds => ShotgunReloadOpenBaselineSeconds;
    public double ShotgunReloadCloseSeconds => ShotgunReloadCloseBaselineSeconds;

    /// <summary>펌프 액션이 평소(과열 아닐 때) 재생되는 데 걸리는 기준 시간(초) —
    /// ShotgunViewModel이 이 값을 "실제로 당기고/미는 동작" 대 "다 당긴 채 멈춰
    /// 있는 시간"의 기준 비율로 써서, 과열로 실제 펌프 재생 시간
    /// (ShotgunReloadTotalSeconds에서 열기/삽탄/닫기를 뺀 나머지)이 이 값보다
    /// 길어져도 늘어난 몫이 전부 "가만히 멈춰 있는 시간"으로만 가지 않고 당기고
    /// 미는 동작 자체가 느려지게 한다.</summary>
    public double ShotgunReloadPumpBaselineSeconds => ShotgunReloadPumpBaselineTime;

    /// <summary>삽탄 사이클 한 번이 차지하는 고정 시간(초) — 이번 재장전에 필요한
    /// 사이클 수(ShotgunReloadCyclesTotal)를 곱한 만큼만 재장전 시간에 더해진다.
    /// 과열이어도 이 값 자체는 절대 늘어나지 않는다.</summary>
    public double ShotgunReloadInsertCycleSeconds => ShotgunReloadPerCycleSeconds;

    /// <summary>다음 한 발이 산탄 지뢰로 충전돼 있는지 — AmmoHud가 폴링해서 "다음
    /// 발사될" 탄약 아이콘을 빨간색으로 표시하는 데 쓴다.</summary>
    public bool IsShotgunMineCharged => _shotgunMineCharged;

    /// <summary>산탄 난사가 지금 활성 상태인지 — AmmoHud가 폴링해서 잔탄 아이콘도
    /// 불타는 듯한 색으로 깜빡이게 하는 데 쓴다.</summary>
    public bool IsShotgunSprayActive => _buffs.CurrentTier(ShotgunSprayId, _conductor.SongPositionSeconds) > 0;

    /// <summary>지금 진행 중인 재장전이 난사 직후의 "과열" 재장전인지 — AmmoHud가
    /// 폴링해서 잔탄 아이콘 옆에 연기 이펙트를 보여주는 데 쓴다.</summary>
    public bool IsShotgunOverheated => _shotgunAmmo.IsOverheated;

    /// <summary>매 프레임 PlayerCombat이 호출(PlayerCombat._Process) — "산탄 난사"
    /// 버프가 활성 상태면 연사 간격(SkillEnhancementEffects.SprayIntervalSeconds)마다
    /// 자동으로 일반탄을 쏜다(판정 고정 Perfect, 탄약 소모 없음). 버프가 막 끝난 순간
    /// (활성→비활성 전환)이면 탄창을 강제로 비우고 SprayOverheatReloadMultiplier배
    /// 오래 걸리는 재장전을 시작한다(배율이 1보다 크면 "과열") — 그 외엔(계속
    /// 비활성이거나 계속 활성이면) 아무 일도 안 한다.
    ///
    /// 난사 콤보를 완성시키는 마지막 좌클릭은 판정과 무관하게 항상 진짜 탄약을
    /// 한 발 소비하므로(PlayerCombat.OnBasicAttackPressed), 활성 상태인 동안은
    /// 매 프레임 탄창을 강제로 가득 채워서 "난사 중엔 항상 풀탄창"을 보장한다.</summary>
    public void Tick(double nowSeconds)
    {
        SyncMagazineSize();
        _gameManager.WeaponReloading = _shotgunAmmo.IsReloading(nowSeconds);

        int sprayLevel = EnhancementLevel(ShotgunSprayId);
        bool sprayActive = _buffs.CurrentTier(ShotgunSprayId, nowSeconds) > 0;
        if (sprayActive)
            _shotgunAmmo.RefillInstantly();

        if (_shotgunSprayWasActive && !sprayActive)
            _shotgunAmmo.ForceEmptyAndReload(nowSeconds, SkillEnhancementEffects.SprayOverheatReloadMultiplier(sprayLevel));
        _shotgunSprayWasActive = sprayActive;

        if (!sprayActive)
            return;
        if (nowSeconds < _shotgunSprayNextFireAtSeconds)
            return;

        _shotgunSprayNextFireAtSeconds = nowSeconds + SkillEnhancementEffects.SprayIntervalSeconds(sprayLevel);
        AutoFireShotgunSprayShot();
    }

    /// <summary>R키(또는 탄 소진 자동 트리거)로 재장전을 요청 — 지금은 산탄총만
    /// 반응한다(다른 무기는 탄약 시스템이 없어 조용히 무시). 이미 재장전 중이거나
    /// 탄창이 가득 찼으면 AmmoMagazine.StartReload가 알아서 아무 일도 안 한다.
    ///
    /// 재장전 시간은 잔탄 부족분(missing)에서 뽑은 삽탄 사이클 수만큼만 늘어난다
    /// (열기/닫기/펌프 기준 시간은 고정, 사이클당 ShotgunReloadPerCycleSeconds만
    /// 추가) — 탄 소진을 자동 트리거(TryConsume, 항상 완전히 빈 상태에서 시작)한
    /// 경우는 override 없이 AmmoMagazine 생성자의 기본 reloadSeconds(항상 최대
    /// 사이클 기준)가 그대로 같은 계산 결과를 내므로 별도 처리가 필요 없다.</summary>
    public void RequestReload(string weaponId)
    {
        if (!_gameManager.TryGetWeapon(weaponId, out WeaponDefinition weapon))
            return;
        if (weapon.Kind != WeaponKind.Shotgun)
            return;

        int missing = _shotgunAmmo.MaxAmmo - _shotgunAmmo.Ammo;
        if (missing <= 0)
            return;
        int cycles = CeilDiv(missing, ShotgunPelletsPerReloadCycle);
        double reloadSeconds = ShotgunReloadOpenBaselineSeconds + ShotgunReloadCloseBaselineSeconds
            + ShotgunReloadPumpBaselineTime + cycles * ShotgunReloadPerCycleSeconds;
        _shotgunAmmo.StartReload(_conductor.SongPositionSeconds, reloadSecondsOverride: reloadSeconds);
    }

    /// <summary>좌클릭 기본 공격(단일 노트) — 장착 무기 종류별로 실제 발사 로직을
    /// 나눈다. 지금은 산탄총만 실질 구현이고, 나머지는 틀만 잡아둔 상태(TODO 로그만
    /// 찍고 아무 것도 스폰하지 않음) — WeaponDefinition.Kind가 늘어나도 이 switch
    /// 하나만 채우면 되게 해뒀다.
    ///
    /// grade는 판정 등급(Perfect/Great/Miss) — 판정에 상관없이 항상 발사되므로
    /// Miss라도 이 메서드가 호출된다. 대신 DamageCalculator.GradeDamageMultiplier로
    /// 판정에 가까울수록 데미지가 커지게 해서 정확도가 여전히 의미 있게 남는다.</summary>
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
    /// (DamageCalculator.ChargeDamageScale). grade 처리는 FireBasicAttack과 동일 —
    /// Miss라도 발사는 되고 데미지만 줄어든다.</summary>
    public void FireChargeAttack(string weaponId, InputGrade grade, double heldSeconds)
    {
        if (!_gameManager.TryGetWeapon(weaponId, out WeaponDefinition weapon))
            return;

        switch (weapon.Kind)
        {
            case WeaponKind.Shotgun:
                double fullChargeSeconds = _conductor.SecondsPerBeat * ShotgunFullChargeBeats;
                // 오래 누를수록 반동/총구 화염도 커지게 — 데미지 스케일과 같은
                // fullChargeSeconds 기준의 chargeRatio(0~1)를 반동과 화염 배율에
                // 각자 다른 상수로 곱해서 각각 독립적으로 조절할 수 있게 한다.
                float chargeRatio = (float)Mathf.Clamp(heldSeconds / fullChargeSeconds, 0.0, 1.0);
                float recoilStrength = 1f + chargeRatio * ChargeRecoilExtraMultiplier;
                float muzzleFlashScale = 1f + chargeRatio * ChargeMuzzleFlashExtraMultiplier;
                FireShotgun(weapon,
                    DamageCalculator.WeaponChargePelletDamage(weapon, grade, heldSeconds, fullChargeSeconds),
                    DamageCalculator.WeaponChargePelletCount(weapon),
                    recoilStrength,
                    muzzleFlashScale);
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
    /// 산탄 강화 배율은 반드시 이 메서드 한 곳에서만 곱한다 — 모든 발사 경로가
    /// 반드시 FireShotgun을 거치게 해서 새 발사 경로가 추가돼도 배율 적용을
    /// 빠뜨릴 수 없게 한다.</summary>
    private void FireShotgun(WeaponDefinition weapon, double damagePerPellet, int pelletCount, float recoilStrength = 1f, float muzzleFlashScale = 1f)
    {
        if (!_shotgunAmmo.TryConsume(_conductor.SongPositionSeconds))
            return;

        double boosted = WithShotgunBoost(damagePerPellet);

        if (_shotgunMineCharged)
        {
            _shotgunMineCharged = false;
            // pelletCount를 그대로 넘겨서(기본 공격이면 weapon.PelletCount, 차지
            // 공격이면 ChargePelletCountMultiplier가 이미 곱해진 값) 지뢰탄이 차지
            // 보너스 위에 자기 배율을 곱하게 한다.
            FireShotgunMines(weapon, boosted, pelletCount, recoilStrength, muzzleFlashScale);
            return;
        }

        FireShotgunPellets(weapon, boosted, pelletCount, recoilStrength: recoilStrength, muzzleFlashScale: muzzleFlashScale);
    }

    /// <summary>산탄총 발사 — 카메라 정면 기준 SpreadDegrees 원뿔 안에 무작위 방향으로
    /// pelletCount개의 Projectile을 동시에 뿌린다. 펠릿 하나하나는 기존 원소 투사체
    /// (Projectile)를 그대로 재사용(이동/충돌/데미지 로직 변경 없음) — Configure의
    /// elementId 자리에 무기 ID를 그대로 태워서 색 표시(ElementColor.For)와
    /// IDamageable.TakeDamage에 동일하게 흘려보낸다.</summary>
    private void FireShotgunPellets(WeaponDefinition weapon, double damagePerPellet, int pelletCount, bool burning = false, float recoilStrength = 1f, float muzzleFlashScale = 1f)
    {
        Vector3 spawnPosition = _muzzlePoint.GlobalPosition;
        Vector3 aimDirection = ComputeAimDirection(spawnPosition);
        TriggerFireEffects(recoilStrength, muzzleFlashScale);

        var (speedMultiplier, spreadMultiplier, pelletBonus) = ShotgunItemModifiers();
        pelletCount += pelletBonus;

        for (int i = 0; i < pelletCount; i++)
        {
            Vector3 direction = RandomSpreadDirection(aimDirection, weapon.SpreadDegrees * spreadMultiplier);

            var pellet = _projectileScene.Instantiate<Projectile>();
            pellet.Configure(direction, damagePerPellet, weapon.Id, burning, speedMultiplier);
            // GlobalPosition은 트리에 들어간 뒤에 설정해야 함 — Godot 4에서 트리 밖 노드에
            // GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨.
            _controller.GetTree().CurrentScene.AddChild(pellet);
            pellet.GlobalPosition = spawnPosition;
        }

        GD.Print($"[SkillCaster] {weapon.DisplayName} 발사! (펠릿 {pelletCount}개, 발당 {damagePerPellet:0.#})");
    }

    /// <summary>"지뢰탄" 콤보로 충전된 한 발 — 일반 펠릿보다 스프레드가 넓고
    /// (ShotgunMineSpreadMultiplier) 개수도 많고(ShotgunMinePelletCountMultiplier)
    /// 개당 데미지도 더 세다(ShotgunMineDamageMultiplier). basePelletCount는
    /// FireShotgun이 넘겨준, 기본/차지 공격에 따라 이미 정해진 펠릿 수(차지면
    /// ChargePelletCountMultiplier가 곱해진 값) — 그 위에 지뢰 배율을 곱하므로
    /// 차지로 쏜 지뢰탄은 두 보너스가 함께 반영된다. 펠릿 각각은 ShotgunMine —
    /// 적을 직접 맞히면 즉시 터지고, 빗나가면 그 자리에 착지해 잠깐 뒤 무장되는
    /// 근접신관 지뢰가 된다. 스프레드는 조준 각도(바닥/정면 등)와 무관하게 항상
    /// 같다.</summary>
    private void FireShotgunMines(WeaponDefinition weapon, double damagePerPellet, int basePelletCount, float recoilStrength = 1f, float muzzleFlashScale = 1f)
    {
        Vector3 spawnPosition = _muzzlePoint.GlobalPosition;
        Vector3 aimDirection = ComputeAimDirection(spawnPosition);
        TriggerFireEffects(recoilStrength, muzzleFlashScale);

        var (speedMultiplier, spreadMultiplier, pelletBonus) = ShotgunItemModifiers();
        int pelletCount = Mathf.Max(1, Mathf.RoundToInt((basePelletCount + pelletBonus) * ShotgunMinePelletCountMultiplier));
        double spreadDegrees = weapon.SpreadDegrees * ShotgunMineSpreadMultiplier * spreadMultiplier;
        double mineDamage = damagePerPellet * ShotgunMineDamageMultiplier * SkillDamageMultiplier(ShotgunMineId);
        int mineLevel = EnhancementLevel(ShotgunMineId);
        float explosionRadius = (float)SkillEnhancementEffects.MineExplosionRadius(mineLevel);
        double aftershock = SkillEnhancementEffects.MineAftershockDamage(mineLevel);

        for (int i = 0; i < pelletCount; i++)
        {
            Vector3 direction = RandomSpreadDirection(aimDirection, spreadDegrees);

            var mine = _shotgunMineScene.Instantiate<ShotgunMine>();
            mine.Configure(direction, mineDamage, weapon.Id, explosionRadius, aftershock, speedMultiplier);
            _controller.GetTree().CurrentScene.AddChild(mine);
            mine.GlobalPosition = spawnPosition;
        }

        GD.Print($"[SkillCaster] 산탄 지뢰 발사! (지뢰 {pelletCount}개, 개당 {mineDamage:0.#})");
    }

    /// <summary>발사 한 번의 공통 부수 효과 — 화면 흔들림/반동 킥, 총구 화염
    /// (muzzleFlashScale로 크기 조절 — 차지/난사는 더 크게), 빈 탄피 배출(총열
    /// 오른쪽으로 튕겨나가 자연스럽게 사라짐). 탄피는 카메라 자식이 아니라 씬
    /// 루트에 스폰되므로(ShellCasingEjectEffectSpawner) 발사 후 카메라가 돌아도
    /// 이미 날아간 탄피는 월드 공간에 그대로 남는다.</summary>
    private void TriggerFireEffects(float recoilStrength, float muzzleFlashScale = 1f)
    {
        _controller.Shake(ShotgunFireShakeTrauma, recoilStrength);
        MuzzleFlashEffectSpawner.Spawn(_muzzlePoint, muzzleFlashScale);
        ShellCasingEjectEffectSpawner.Spawn(_controller, _muzzlePoint.GlobalPosition, _controller.Camera.GlobalTransform.Basis);
    }

    /// <summary>총구(spawnPosition)에서, 카메라가 정면으로 MuzzleConvergenceDistance
    /// 만큼 나아간 지점(조준점)을 향하는 방향 — 총구가 카메라 중심에서 옆으로
    /// 떨어져 있어도 이 거리 근방에서는 조준선과 일치하게 만든다.</summary>
    private Vector3 ComputeAimDirection(Vector3 spawnPosition)
    {
        var camera = _controller.Camera;
        Vector3 forward = -camera.GlobalTransform.Basis.Z;
        return (camera.GlobalPosition + forward * MuzzleConvergenceDistance - spawnPosition).Normalized();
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

    /// <summary>산탄총 콤보 스킬 "산탄 강화" — shotgun_boost 악보를 맞출 때마다 지속시간이
    /// 9초로 갱신된다(BuffTracker.Trigger). 지속시간 안에 다시 맞추면 단계가 오르지만,
    /// 최대 단계는 스킬 강화 횟수로 정해진다(DamageCalculator.ShotgunBoostMaxTier) —
    /// 강화가 없으면 최대 1단계라 단계는 그대로고 지속시간만 갱신된다. 데미지 배율은
    /// 여기서 적용하지 않는다 — FireBasicAttack/FireChargeAttack이 매 발사 시점에
    /// ShotgunBoostTier를 직접 조회해서 적용하므로, 여기서는 상태(단계/만료 시각)만
    /// 갱신한다. Trigger 직후라야 새 단계를 알 수 있어서, 라벨("1강"/"2강"/"3강")은
    /// 그 다음에 짓는다.</summary>
    private void ActivateShotgunBoost()
    {
        int maxTier = DamageCalculator.ShotgunBoostMaxTier(EnhancementLevel(ShotgunBoostId));
        _buffs.Trigger(ShotgunBoostId, maxTier, ShotgunBoostDurationSeconds, _conductor.SongPositionSeconds);
        _buffs.SetLabel(ShotgunBoostId, $"{ShotgunBoostTier}강");
        GD.Print($"[SkillCaster] 산탄 강화 발동! {ShotgunBoostTier}/{maxTier}단계 ({ShotgunBoostDurationSeconds:0}초)");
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
    /// 맞춘다(대기 없이 즉발). 버프 바 아이콘 문구는 항상 "난사" 고정.</summary>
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

        double boosted = WithShotgunBoost(DamageCalculator.WeaponPelletDamage(weapon, InputGrade.Perfect))
            * SkillDamageMultiplier(ShotgunSprayId);
        FireShotgunPellets(weapon, boosted, weapon.PelletCount, burning: true, muzzleFlashScale: ShotgunSprayMuzzleFlashScale);
    }

    /// <summary>산탄총 콤보 스킬 "충격탄" — 바라보는 방향으로 일반탄 한 발을 쏘고
    /// (FireShotgunPellets 직접 호출, AutoFireShotgunSprayShot과 동일하게 탄약
    /// 소모 없이 판정 고정 Perfect), 그 반동으로 정확히 반대 방향으로 튕겨나간다
    /// (FpsController.LaunchImpact). "바라보는 방향"은 발사 순간의 카메라 정면을
    /// 기준으로 한 번만 계산 — 비행 중 시점을 돌려도 이미 정해진 궤적은 안
    /// 바뀐다. 발사와 동시에 플레이어 발밑에서 충격파가 퍼지는 이펙트
    /// (ShockwaveEffect)를 스폰하고, 그 반경 안 "monster" 그룹 전부에 고정
    /// 데미지(ShotgunImpactShockwaveDamage)를 주면서 충격파 중심(플레이어 위치)
    /// 으로 끌어당긴다. 스킬 강화를 했다면 그 자리에 블랙홀이 남는다(SpawnBlackHole). 쏘는 순간
    /// 플레이어는 ShotgunImpactInvulnerableSeconds 동안 무적이 된다.</summary>
    private void ActivateShotgunImpact()
    {
        if (!_gameManager.TryGetWeapon("shotgun", out WeaponDefinition weapon))
            return;

        var camera = _controller.Camera;
        Vector3 forward = -camera.GlobalTransform.Basis.Z;

        double impactMultiplier = SkillDamageMultiplier(ShotgunImpactId);
        double boosted = WithShotgunBoost(DamageCalculator.WeaponPelletDamage(weapon, InputGrade.Perfect)) * impactMultiplier;
        FireShotgunPellets(weapon, boosted, weapon.PelletCount);

        _controller.LaunchImpact(-forward * ShotgunImpactLaunchSpeed);
        _controller.Health?.GrantInvulnerability(ShotgunImpactInvulnerableSeconds);

        Vector3 shockwaveCenter = _controller.GlobalPosition;
        ShockwaveEffectSpawner.Spawn(_controller, shockwaveCenter, ShotgunImpactShockwaveRadius);
        ApplyShockwavePull(shockwaveCenter, weapon.Id, ShotgunImpactShockwaveDamage * impactMultiplier);

        if (SkillEnhancementEffects.ImpactBlackHole(EnhancementLevel(ShotgunImpactId)) is { } blackHole)
            SpawnBlackHole(shockwaveCenter, blackHole, boosted * weapon.PelletCount, weapon.Id);

        GD.Print("[SkillCaster] 충격탄 발동! 반동으로 튕겨나갑니다.");
    }

    /// <summary>충격파가 퍼진 자리에 블랙홀 필드(BlackHoleField)를 남긴다 — 플레이어는 충격탄의
    /// 반동으로 이미 튕겨나가는 중이라, 필드는 플레이어를 따라가지 않고 그 자리에 고정된다.
    /// volleyDamage는 산탄 한 번 분량의 피해 — 지속 피해와 붕괴 폭발이 여기에 Spec의 배율을 곱한다.</summary>
    private void SpawnBlackHole(Vector3 center, BlackHoleSpec spec, double volleyDamage, string weaponId)
    {
        var field = new BlackHoleField();
        field.Configure(spec, volleyDamage, weaponId);
        _controller.GetTree().CurrentScene.AddChild(field);
        field.GlobalPosition = center;
    }

    /// <summary>충격파 반경 안 "monster" 그룹 전부에 고정 데미지를 주고
    /// (Enemy.TakeDamage) 충격파 중심으로 끌어당긴다(Enemy.Pull).</summary>
    private void ApplyShockwavePull(Vector3 center, string weaponId, double shockwaveDamage)
    {
        foreach (Node node in _controller.GetTree().GetNodesInGroup(Groups.Monster))
        {
            if (node is not Node3D body)
                continue;
            if (body.GlobalPosition.DistanceTo(center) > ShotgunImpactShockwaveRadius)
                continue;

            if (body is IDamageable damageable)
                damageable.TakeDamage(shockwaveDamage, weaponId);
            if (body is Enemy enemy)
                enemy.Pull(center, ShotgunImpactPullSpeed);
        }
    }

}
