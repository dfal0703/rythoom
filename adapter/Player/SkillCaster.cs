using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Core.Combat;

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
    private readonly PackedScene _projectileScene;
    private readonly PackedScene _fireTornadoScene;
    private readonly PackedScene _fireAuraScene;
    private readonly PackedScene _fireLaserScene;
    private readonly float _muzzleOffset;
    private readonly float _fireTornadoMaxRange;

    /// <summary>몸(FpsController)이 아니라 카메라의 자식으로 붙이는 레이저의 시작점 —
    /// 카메라 정중앙 축에서 살짝 비켜서(HandOrbs의 오른손 구체와 같은 자리, 총기
    /// 뷰모델처럼) 둔다. 위치·방향이 카메라와 정확히 일치하면(Vector3.Zero) 고개를
    /// 돌려도 화면상 위치가 안 변해서 화면에 붙은 스티커처럼 보이는 문제가 있었다 —
    /// 살짝 비켜두면 조준점(화면 중앙)으로 수렴하는 대각선으로 보여서 원근감이 생긴다.</summary>
    private static readonly Vector3 LaserMuzzleOffset = new(0.3f, -0.25f, 0f);

    public SkillCaster(FpsController controller, GameManager gameManager,
        PackedScene projectileScene, PackedScene fireTornadoScene, PackedScene fireAuraScene, PackedScene fireLaserScene,
        float muzzleOffset, float fireTornadoMaxRange)
    {
        _controller = controller;
        _gameManager = gameManager;
        _projectileScene = projectileScene;
        _fireTornadoScene = fireTornadoScene;
        _fireAuraScene = fireAuraScene;
        _fireLaserScene = fireLaserScene;
        _muzzleOffset = muzzleOffset;
        _fireTornadoMaxRange = fireTornadoMaxRange;
    }

    public void FireProjectile(string elementId)
    {
        if (!_gameManager.TryGetElement(elementId, out ElementDefinition element))
            return;

        var camera = _controller.Camera;
        Vector3 direction = -camera.GlobalTransform.Basis.Z;
        Vector3 spawnPosition = camera.GlobalPosition + direction * _muzzleOffset;
        double damage = DamageCalculator.SingleElementDamage(element);

        var projectile = _projectileScene.Instantiate<Projectile>();
        projectile.Configure(direction, damage, elementId);
        // GlobalPosition은 트리에 들어간 뒤에 설정해야 함 — Godot 4에서 트리 밖 노드에
        // GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨.
        _controller.GetTree().CurrentScene.AddChild(projectile);
        projectile.GlobalPosition = spawnPosition;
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
