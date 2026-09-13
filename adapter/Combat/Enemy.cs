using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Core.Combat;
using Rythoom.Core.MapGen;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 오픈 아레나에 스폰되는 적. 피격 반응(스쿼시 애니메이션, 데미지 숫자, damageable
/// 그룹 등록)은 SandbagDummy와 같은 방식을 따르되, 체력이 있어 다 닳으면 죽고
/// 플레이어를 향해 걸어간다는 점이 다르다.
///
/// 물리 기반 이동 + 이중 안전망 — CollisionMask에 지형 레이어를 포함하고
/// FloorMaxAngle을 관대하게(기본 85도) 잡아 실제 지형 메쉬 위를 걷고 MoveAndSlide로
/// 경사를 타고 오르내린다. Jolt가 가파른 콘케이브 트라이메시에서 드물게 바닥 접촉을
/// 잃고 자유낙하하는 경우에 대비해 안전망을 두 겹 둔다:
/// 1) TerminalFallSpeed — Velocity.Y 하한을 매 프레임 잘라 속도가 무한정 커지는
///    것을 막는다.
/// 2) RecoverIfFallenThroughTerrain — 실제 위치가 그 지점의 진짜 지면 높이보다
///    FallRecoveryThreshold 이상 아래로 벌어지면 즉시 지면으로 복구하고 수직
///    속도를 0으로 만든다.
/// 둘 다 평소엔 개입하지 않고 물리가 실패했을 때만 조용히 붙잡아준다.
///
/// CharacterBody3D인 이유: Projectile/TickDamageEffect의 피격 판정(Area3D가
/// PhysicsBody3D를 감지)에 걸리려면 StaticBody가 아니라 실제로 움직이는 바디여야 하고,
/// 장애물과도 자연스럽게 충돌해야 하기 때문.
/// </summary>
public partial class Enemy : CharacterBody3D, IDamageable, IContactDamageSource
{
	private static readonly Texture2D GoblinTexture = GD.Load<Texture2D>("res://resources/sprite/enemy/goblin_sprite.png");
	/// <summary>"재앙의 군단" 전용 흑백 스프라이트 — 새 에셋 없이 GoblinTexture를
	/// 런타임에 한 번 흑백으로 변환해서 재사용한다(정적 필드라 텍스처당 딱 한 번만
	/// 계산됨).</summary>
	private static readonly Texture2D LegionGoblinTexture = BuildGrayscaleTexture(GoblinTexture);

	/// <summary>Texture2D의 픽셀을 휘도(표준 Rec.601 가중치) 기준으로 흑백 변환한
	/// 새 텍스처를 만든다 — 알파는 그대로 유지해서 실루엣 모양은 안 바뀐다.</summary>
	private static Texture2D BuildGrayscaleTexture(Texture2D source)
	{
		Image image = source.GetImage();
		image.Convert(Image.Format.Rgba8);

		for (int y = 0; y < image.GetHeight(); y++)
		{
			for (int x = 0; x < image.GetWidth(); x++)
			{
				Color c = image.GetPixel(x, y);
				float luma = c.R * 0.299f + c.G * 0.587f + c.B * 0.114f;
				image.SetPixel(x, y, new Color(luma, luma, luma, c.A));
			}
		}

		return ImageTexture.CreateFromImage(image);
	}

	[Export] public NodePath IconPath = "Icon";
	/// <summary>아이콘이 카메라를 향해 회전하는 최대 속도(도/초) — Billboard를
	/// Disabled로 두고 매 물리 프레임 SpriteBillboard.RotateTowardCamera로 이 속도
	/// 상한을 걸며 직접 갱신한다(카메라가 스치듯 지나가도 살짝 뒤처지며 따라옴).</summary>
	[Export] public float IconBillboardMaxDegreesPerSecond = 240f;
	/// <summary>카메라가 위/아래에 있을 때 아이콘이 상하로 기울어질 수 있는 최대
	/// 각도 — 납작한 2D 실루엣이라 세로로 크게 눕듯이 기울면 훨씬 부자연스러워
	/// 보여서 좌우 회전보다 훨씬 낮게 잡는다(SpriteBillboard.RotateTowardCamera
	/// 참고).</summary>
	[Export] public float IconBillboardMaxPitchDegrees = 10f;
	[Export] public float SquashDuration = 0.06f;
	[Export] public float RecoverDuration = 0.24f;

	/// <summary>사망 연출 — 빌보드 스프라이트는 카메라를 향해 매 프레임 방향이
	/// 재계산되지만, 화면과 수직인 축(로컬 Z, 롤)으로의 회전은 billboard 셰이더가
	/// 건드리지 않고 그대로 반영된다 — 이 특성을 이용해 몸체 전체를 로컬 Z축으로
	/// 넘어뜨린다. 항상 정확히 카메라 반대쪽으로 쓰러지는 진짜 3D 낙하는 아니지만,
	/// 빨간 틴트 + 회전 + 가라앉음을 함께 주면 "쓰러져 죽는다"는 인상은 충분히
	/// 준다.</summary>
	[Export] public Color DeathTintColor = new(0.85f, 0.15f, 0.15f, 1f);
	[Export] public float DeathTintDuration = 0.2f;
	[Export] public float DeathFallDegrees = 85f;
	[Export] public float DeathFallDuration = 0.5f;
	[Export] public float DeathSinkDistance = 0.3f;

	/// <summary>"재앙의 군단" 전용 검은색 오오라 — DarkVariant일 때만 보이고 나머지
	/// 몬스터는 항상 숨겨진 채로 남는다. 별도 파티클/텍스처 없이 enemy.tscn의
	/// 반투명 검은 구체를 스케일/알파로 숨쉬듯 부풀렸다 줄이는 방식(BlackAltar.
	/// OnBossAltarReady와 같은 사인파 펄스 기법)으로 "발산되는" 느낌을 낸다. 오라
	/// SphereMesh는 단면 렌더링(cull_mode=Back)에 낮은 세그먼트(16/8)를 써서 여러
	/// 마리가 겹쳐도 오버드로우가 크지 않다.</summary>
	[Export] public NodePath AuraPath = "Aura";
	[Export] public float AuraPulseHz = 0.6f;
	[Export] public float AuraBaseScale = 1.0f;
	[Export] public float AuraScaleAmplitude = 0.18f;
	[Export] public float AuraBaseAlpha = 0.35f;
	[Export] public float AuraAlphaAmplitude = 0.2f;

	private MeshInstance3D? _aura;

	/// <summary>목표(플레이어)와 이 거리보다 가까워지면 멈춘다 — 0으로 두면 정확히 그
	/// 지점을 못 맞혀서 제자리에서 미세하게 떨림이 생길 수 있어 어느 정도 여유를 둔다.</summary>
	[Export] public float StopDistance = 0.6f;

	/// <summary>"충격탄" 충격파에 끌려올 때(Pull) 목표(충격파 중심, 보통 플레이어
	/// 위치)와 이 거리보다 가까워지면 멈춘다 — 플레이어+몬스터 콜리전 반폭 합
	/// (0.4+0.4=0.8)보다 짧으면 몸통끼리 파고들어 Jolt가 겹침을 풀려고 몬스터를
	/// 플레이어 머리 위로 밀어낸다. 그 합보다 넉넉하게 잡는다.</summary>
	[Export] public float PullStopDistance = 0.9f;

	[Export] public float Gravity = 20f;

	/// <summary>몬스터가 물리적으로 "바닥"(오를 수 있음)으로 취급하는 최대 경사(도) —
	/// 플레이어(≈36.87도)보다 훨씬 관대해야 절벽 대부분을 오를 수 있다. 지형 메쉬가
	/// 대각선(TerrainHeightField.QuadTriangleSlopes)으로 갈라지는 체커보드 패턴이라
	/// 실제 최대 경사는 단순 추정(높이차/TerrainStep)보다 훨씬 가파르다(HeightStep=3
	/// 기준 실측 최악 ~69.9도, 4→75.0도, 5→78.2도) — HeightStep/MaxAdjacentTierJump를
	/// 올리면 이 값도 같이 올릴 것, 안 그러면 몬스터가 절벽에서 못 올라온다.</summary>
	[Export] public float FloorMaxAngleDegrees = 85f;

	/// <summary>지면 위로 띄우는 높이 — enemy.tscn의 BoxShape3D size.y=1.0의 절반과
	/// 맞춰야 콜리전 바닥이 지면에 정확히 닿는다. EnemySpawner.SpawnGroundOffset과
	/// 같은 값으로 유지할 것. 낙하 안전망(FallRecoveryThreshold)이 복구할 때도 이
	/// 오프셋만큼 지면 위로 되돌린다.</summary>
	[Export] public float GroundOffset = 0.5f;

	/// <summary>Velocity.Y가 이보다 더 떨어지지 않게 매 프레임 잘라낸다 — is_on_floor()가
	/// false로 잘못 보고되는 동안(위치는 실제로 지면에 붙들려 있는데) 중력이 계속
	/// 누적돼 방치된 몬스터의 속도가 무한정 커질 수 있다. FallRecoveryThreshold가
	/// 위치는 매 프레임 바로잡아도, 속도 자체가 한 프레임 만에 지형을 뚫고 지나갈
	/// 만큼(거리=속도×delta) 커지는 건 이 상한이 따로 막는다.</summary>
	[Export] public float TerminalFallSpeed = 40f;

	/// <summary>실제 위치가 그 지점의 진짜 지면 높이보다 이만큼(m) 아래로 벌어지면 물리가
	/// 실패했다고 보고 즉시 지면으로 복구한다 — 절벽 하나 높이(기본 HeightStep=3m) 근처로
	/// 잡아서, 정상적인 경사 이동(항상 실제 지면과 거의 붙어 있음)은 절대 건드리지 않고
	/// Jolt가 바닥 접촉을 완전히 잃고 자유낙하하는 버그만 빠르게(0.5~0.6초 안) 잡는다.</summary>
	[Export] public float FallRecoveryThreshold = 2.5f;

	/// <summary>다른 몬스터를 벽처럼 타고 오르는 기능 — 이동 방향 앞쪽을 레이캐스트로
	/// 직접 찔러 다른 몬스터의 실제 콜리전 표면 높이를 재고, 그 높이까지만
	/// (MoveToward로 부드럽게) 위치를 직접 끌어올린다. Velocity에 속도를 얹는
	/// 방식이 아니라 레이캐스트가 찾은 실제 지오메트리가 상한이므로, 별도 높이
	/// 비교 없이도 구조적으로 그 이상 못 올라간다. ClimbOverBlockingMonsters
	/// 참고.</summary>
	[Export] public float ClimbProbeDistance = 0.5f;
	/// <summary>레이캐스트를 아래로 쏘기 시작하는, 지금 위치 기준 높이(m) — 이보다
	/// 높은 장애물은 애초에 감지되지 않으므로 사실상 "한 번에 탈 수 있는 최대
	/// 높이" 역할도 겸한다(몬스터 콜리전 높이 1.0보다 넉넉하게).</summary>
	[Export] public float ClimbMaxStepHeight = 1.3f;
	[Export] public float ClimbRiseSpeed = 6f;

	/// <summary>"충격탄" 스킬의 충격파가 발동하면 SkillCaster가 이 시간(초) 동안
	/// velocity.X/Z를 매 프레임 Pull이 지정한 지점 쪽으로 강제한다 — 그동안은
	/// _target(플레이어) 추격을 건너뛰고, 시간이 다 되면 자동 복귀한다.</summary>
	[Export] public float PullDuration = 0.5f;

	/// <summary>Pull이 걸리는 순간부터 이 시간(초) 동안 TakeDamage를 전부 무시한다 —
	/// 끌려오는 동안 여러 몬스터가 한 지점(플레이어 앞)에 뭉치는데, 그대로 계속
	/// 쏘면 펠릿 하나하나가 각자 명중 판정을 받아 순식간에 과다 피해를 입는다.
	/// PullDuration보다 살짝 길게 잡아 끌려오는 내내 + 도착 직후까지 보호한다.
	/// 최초 충격파 데미지(SkillCaster.ApplyShockwavePull)는 Pull 호출보다 먼저
	/// 적용되므로 이 무적과 무관하게 정상적으로 들어간다.</summary>
	[Export] public float PullInvincibilitySeconds = 1f;

	private float _pullTimer;
	private Vector3 _pullTarget;
	private float _pullSpeed;
	private float _pullInvincibleTimer;

	private Sprite3D? _icon;

	private HitSquashEffect _hitSquash = null!;
	private EnemyDefinition _definition = new("enemy", "Enemy", 30.0, 2.0, 5.0, false);
	private double _health;
	private bool _dead;

	private TerrainHeightField? _heightField;
	private Node3D? _target;

	private int _climbProbeCounter;
	private float _climbProbeAccumulatedDelta;

	/// <summary>PlayerHurtZone이 IContactDamageSource로 읽는 값 — 몬스터 종류마다
	/// 다르다("재앙의 군단"은 4배).</summary>
	public double ContactDamage => _definition.ContactDamage;

	public void Configure(EnemyDefinition definition, TerrainHeightField heightField, Node3D target)
	{
		_definition = definition;
		_health = definition.MaxHealth;
		_heightField = heightField;
		_target = target;
	}

	public override void _Ready()
	{
		AddToGroup("damageable");
		// "충격탄" 스킬 비행 중 몬스터 충돌만 선택적으로 무시하기 위한 그룹 —
		// FpsController.SetMonsterCollisionIgnored 참고. 레이어/마스크 대신
		// CharacterBody3D 충돌 예외 목록을 쓰므로 Projectile/ShotgunMine의 Area3D
		// 피격 판정(damageable 그룹, 레이어 기반)에는 영향을 주지 않는다.
		AddToGroup("monster");
		SetupIcon();
		SetupAura();
		_hitSquash = new HitSquashEffect(this, SquashDuration, RecoverDuration);
		FloorMaxAngle = Mathf.DegToRad(FloorMaxAngleDegrees);
		// 레이어 1(장애물/경계벽) + 레이어 2(지형) — 실제 지형 메쉬와 물리적으로 충돌하며
		// FloorMaxAngle 안에서는 경사를 타고 오른다(player.tscn과 같은 마스크).
		CollisionMask = 3;
	}

	/// <summary>DarkVariant가 아닌 몬스터는 SetupAura가 _aura를 null로 남겨두므로
	/// 매 프레임 즉시 반환 — 오오라 연산 비용이 전혀 들지 않는다.</summary>
	public override void _Process(double delta)
	{
		if (_aura is null)
			return;

		double now = Time.GetTicksMsec() / 1000.0;
		float pulse = (float)(Mathf.Sin(now * Mathf.Tau * AuraPulseHz) * 0.5 + 0.5);

		_aura.Scale = Vector3.One * (AuraBaseScale + pulse * AuraScaleAmplitude);

		if (_aura.MaterialOverride is StandardMaterial3D material)
		{
			Color c = material.AlbedoColor;
			// 커질 때(pulse↑) 옅어지고, 작아질 때 진해져서 "뭉쳤다 퍼진다"는 느낌을 낸다.
			material.AlbedoColor = c with { A = AuraBaseAlpha + (1f - pulse) * AuraAlphaAmplitude };
		}
	}

	private void SetupIcon()
	{
		if (!HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
			return;
		// Billboard는 Disabled로 두고 _PhysicsProcess에서 직접 회전 속도를 제한하며
		// 갱신한다(IconBillboardMaxDegreesPerSecond 참고).
		SpriteBillboard.ApplyTo(icon, _definition.DarkVariant ? LegionGoblinTexture : GoblinTexture,
			billboard: BaseMaterial3D.BillboardModeEnum.Disabled);
		_icon = icon;
	}

	private void SetupAura()
	{
		if (!_definition.DarkVariant || !HasNode(AuraPath) || GetNode(AuraPath) is not MeshInstance3D aura)
			return;
		_aura = aura;
		_aura.Visible = true;
	}

	/// <summary>"충격탄" 충격파 반경 안의 몬스터를 towardPosition(충격파 중심, 보통
	/// 플레이어 위치) 쪽으로 PullDuration 동안 끌어당긴다. SkillCaster가 충격파
	/// 스폰과 동시에 반경 안 "monster" 그룹 전부에 호출한다.</summary>
	public void Pull(Vector3 towardPosition, float speed)
	{
		if (_dead)
			return;
		_pullTimer = PullDuration;
		_pullTarget = towardPosition;
		_pullSpeed = speed;
		_pullInvincibleTimer = PullInvincibilitySeconds;
	}

	public override void _PhysicsProcess(double delta)
	{
		// 사망(_dead) 이후에도 계속 갱신 — 사망 연출 중에도 계속 카메라를 향해야
		// 하므로 아래 이동/AI 로직의 _dead 조기 반환보다 먼저 실행한다.
		if (_icon is not null && GetViewport().GetCamera3D() is { } camera)
			SpriteBillboard.RotateTowardCamera(_icon, camera, IconBillboardMaxDegreesPerSecond, (float)delta, IconBillboardMaxPitchDegrees);

		if (_dead || _target is null)
			return;

		if (_pullInvincibleTimer > 0f)
			_pullInvincibleTimer -= (float)delta;

		Vector3 velocity = Velocity;
		velocity.Y = Mathf.Max(velocity.Y - Gravity * (float)delta, -TerminalFallSpeed);

		// 오르기 판정용으로 "원래 가려던 방향"을 따로 기억해둔다 — MoveAndSlide 이후의
		// Velocity는 쓸 수 없다: 박스 콜라이더끼리 평평한 면으로 정면 충돌하면 미끄러질
		// 각도가 거의 없어 MoveAndSlide가 그 방향 속도를 거의 0으로 흡수해버리고,
		// 그러면 막혀서 멈춘 바로 그 순간에 "안 움직이는 중"으로 오판해 오르기 판정이
		// 실행되지 않는다.
		Vector3 intendedDir = Vector3.Zero;

		if (_pullTimer > 0f)
		{
			_pullTimer -= (float)delta;
			Vector3 toPull = _pullTarget - GlobalPosition;
			toPull.Y = 0f;

			if (toPull.Length() > PullStopDistance)
			{
				intendedDir = toPull.Normalized();
				velocity.X = intendedDir.X * _pullSpeed;
				velocity.Z = intendedDir.Z * _pullSpeed;
			}
			else
			{
				velocity.X = 0f;
				velocity.Z = 0f;
			}
		}
		else
		{
			Vector3 toTarget = _target.GlobalPosition - GlobalPosition;
			toTarget.Y = 0f;

			if (toTarget.Length() > StopDistance)
			{
				intendedDir = toTarget.Normalized();
				velocity.X = intendedDir.X * (float)_definition.MoveSpeed;
				velocity.Z = intendedDir.Z * (float)_definition.MoveSpeed;
			}
			else
			{
				velocity.X = 0f;
				velocity.Z = 0f;
			}
		}

		Velocity = velocity;
		MoveAndSlide();

		// 오르기 판정 레이캐스트(최대 3발)를 매 물리 프레임 대신 ClimbProbeIntervalFrames
		// 프레임마다 한 번만 쏜다 — 몬스터 수에 비례해 스케일하는 부분이라 순수
		// 최적화로 완화한다. 건너뛴 프레임들의 delta를 누적해서 넘기므로
		// ClimbRiseSpeed 기준 실제 상승 속도(m/s)는 그대로 유지된다.
		_climbProbeAccumulatedDelta += (float)delta;
		_climbProbeCounter++;
		if (_climbProbeCounter >= ClimbProbeIntervalFrames)
		{
			_climbProbeCounter = 0;
			ClimbOverBlockingMonsters(intendedDir, _climbProbeAccumulatedDelta);
			_climbProbeAccumulatedDelta = 0f;
		}
		RecoverIfFallenThroughTerrain();
	}

	/// <summary>이동 방향 앞쪽(ClimbProbeDistance)에서 ClimbMaxStepHeight 높이부터
	/// 바로 아래로 레이캐스트를 쏴서 다른 "monster"의 실제 콜리전 표면을 찾고, 맞으면
	/// 그 높이(+GroundOffset)까지만 ClimbRiseSpeed로 부드럽게 끌어올린다. "monster"
	/// 그룹만 대상이라 플레이어는 안 걸리지만, hitNode.IsInGroup("player")도 방어적
	/// 으로 한 번 더 제외한다. 레이 하나만 쏘면 이웃 폭(~0.8m) 대비 살짝만 어긋나도
	/// 빗나가므로, 이동 방향을 따라 여러 지점(ClimbProbeDistanceFractions)을 순서대로
	/// 찔러 명중률을 높인다.</summary>
	private static readonly float[] ClimbProbeDistanceFractions = { 0.3f, 0.6f, 1.0f };

	/// <summary>오르기 판정 레이캐스트를 매 물리 프레임이 아니라 이 프레임마다 한 번씩만
	/// 쏜다 — 60fps 기준 2프레임(약 33ms)이라 체감 차이 없이 레이캐스트 수를 절반으로
	/// 줄인다.</summary>
	private const int ClimbProbeIntervalFrames = 2;

	private void ClimbOverBlockingMonsters(Vector3 intendedDir, float delta)
	{
		if (intendedDir.LengthSquared() < 0.01f)
			return; // 원래 가려던 방향이 없으면(목표에 거의 도착) 오를 이유도 없다.

		Vector3 moveDir = intendedDir.Normalized();
		var spaceState = GetWorld3D().DirectSpaceState;
		var exclude = new Godot.Collections.Array<Rid> { GetRid() };

		foreach (float fraction in ClimbProbeDistanceFractions)
		{
			Vector3 probeOrigin = GlobalPosition + moveDir * (ClimbProbeDistance * fraction) + Vector3.Up * ClimbMaxStepHeight;
			Vector3 probeEnd = probeOrigin + Vector3.Down * (ClimbMaxStepHeight + 0.5f);

			var query = PhysicsRayQueryParameters3D.Create(probeOrigin, probeEnd);
			query.Exclude = exclude;
			var hit = spaceState.IntersectRay(query);
			if (hit.Count == 0)
				continue;
			if (hit["collider"].As<GodotObject>() is not Node hitNode || !hitNode.IsInGroup("monster") || hitNode.IsInGroup("player"))
				continue;

			float targetY = hit["position"].AsVector3().Y + GroundOffset;
			if (targetY <= GlobalPosition.Y + 0.02f)
				continue; // 이미 그 높이거나 더 위 — 이 지점은 오를 이유 없음(다른 지점은 계속 검사).

			Vector3 pos = GlobalPosition;
			pos.Y = Mathf.MoveToward(pos.Y, targetY, ClimbRiseSpeed * delta);
			GlobalPosition = pos;

			if (Velocity.Y < 0f)
			{
				Vector3 velocity = Velocity;
				velocity.Y = 0f; // 오르는 중엔 낙하 속도를 취소 — 다음 프레임부터 중력이 다시 자연스럽게 붙는다.
				Velocity = velocity;
			}
			return;
		}
	}

	/// <summary>Jolt가 드물게 바닥 접촉을 완전히 잃고 자유낙하하는 경우를 잡는
	/// 안전망 — 정상적인 물리 상태에서는 발동하지 않는다.</summary>
	private void RecoverIfFallenThroughTerrain()
	{
		if (_heightField is null)
			return;

		Vector3 pos = GlobalPosition;
		float groundY = (float)_heightField.SampleHeight(pos.X, pos.Z) + GroundOffset;
		if (groundY - pos.Y <= FallRecoveryThreshold)
			return;

		pos.Y = groundY;
		GlobalPosition = pos;
		Vector3 velocity = Velocity;
		velocity.Y = 0f;
		Velocity = velocity;
	}

	public void TakeDamage(double amount, string elementId)
	{
		if (_dead || _pullInvincibleTimer > 0f)
			return;

		_health -= amount;
		DamageNumberSpawner.Spawn(this, GlobalPosition + Vector3.Up * 1.3f, amount, elementId);

		if (_health <= 0)
		{
			Die();
			return;
		}

		_hitSquash.Play();
	}

	private const string LegionId = "legion";

	private void Die()
	{
		if (_dead)
			return;
		_dead = true;
		GD.Print($"[Enemy] {_definition.DisplayName} 처치됨");

		var gameManager = GetNode<GameManager>("/root/GameManager");
		// 사망 화면 "처치한 유닛" 표시용 — 종류 무관, 상한 없이 전부 센다.
		gameManager.RegisterKill();

		// "일반 몬스터 처치" 목표는 일반 몬스터 전용 — 별도 타이머로 등장하는
		// "재앙의 군단"은 이 카운터에 안 들어간다.
		if (_definition.Id != LegionId)
			gameManager.RegisterNormalMonsterKill();

		PlayDeathAnimation();
	}

	/// <summary>빨갛게 물들면서 옆으로 픽 쓰러지고 가라앉는 짧은 연출 뒤에 먼지
	/// 이펙트를 띄우고 사라진다.</summary>
	private void PlayDeathAnimation()
	{
		var tween = CreateTween();
		tween.SetParallel(true);

		if (HasNode(IconPath) && GetNode(IconPath) is Sprite3D icon)
		{
			tween.TweenProperty(icon, "modulate", DeathTintColor, DeathTintDuration)
				.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
		}

		tween.TweenProperty(this, "rotation:z", Mathf.DegToRad(DeathFallDegrees), DeathFallDuration)
			.SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);
		tween.TweenProperty(this, "position:y", Position.Y - DeathSinkDistance, DeathFallDuration)
			.SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);

		tween.Chain().TweenCallback(Callable.From(FinishDeath));
	}

	private void FinishDeath()
	{
		EnemyDeathEffectSpawner.Spawn(this, GlobalPosition);
		QueueFree();
	}
}
