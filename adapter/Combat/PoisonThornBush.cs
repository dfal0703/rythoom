using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 숲 맵의 독가시 덤불. 플레이어가 반경(Radius) 안에 닿아 있는 동안 중독을 건다(PlayerHealth.ApplyPoison —
/// 수치는 PoisonBush) — 덤불을 벗어나도 지속시간이 남아 있는 동안은 독이 계속 들어온다. 몬스터는 영향을 받지
/// 않는다. 알림은 새 판 기준으로 NoticeIntervalSeconds에 한 번만 띄운다(덤불 가장자리를 스칠 때마다 뜨지 않게).
///
/// 외형은 코드로 만든다 — 어두운 초록 덤불 덩어리와 보랏빛 가시, 범위를 보여주는 바닥 고리(다가가기 전에 피할 수
/// 있게). 시간은 _PhysicsProcess를 쓰므로 일시정지 중에는 멈춘다.
/// </summary>
public partial class PoisonThornBush : Node3D
{
    [Export] public float Radius = 2f;
    /// <summary>이 높이 차(m) 이상 위/아래에 있으면 범위 안으로 치지 않는다 — 절벽 위/아래에서 평면 거리만 맞아
    /// 중독되는 걸 막는다.</summary>
    [Export] public float MaxVerticalReach = 2.5f;
    [Export] public double NoticeIntervalSeconds = 6.0;

    private static readonly Color LeafColor = new(0.13f, 0.3f, 0.14f);
    private static readonly Color ThornColor = new(0.55f, 0.2f, 0.65f);
    private static readonly Color RingColor = new(0.6f, 0.25f, 0.75f, 0.55f);
    private static double _lastNoticeBattleSeconds = double.NegativeInfinity;

    private GameManager _gameManager = null!;
    private Node3D? _player;
    private PlayerHealth? _playerHealth;

    public override void _Ready()
    {
        AddToGroup("poison_bush");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        BuildVisuals();
    }

    private void BuildVisuals()
    {
        var random = new RandomNumberGenerator { Seed = (ulong)GetInstanceId() };

        var ring = AddMesh(new TorusMesh { InnerRadius = Radius - 0.1f, OuterRadius = Radius }, RingColor, unshaded: true);
        ring.Position = new Vector3(0f, 0.06f, 0f);
        ring.Scale = new Vector3(1f, 0.25f, 1f);
        var floor = AddMesh(new CylinderMesh { TopRadius = Radius, BottomRadius = Radius, Height = 0.02f, RadialSegments = 32 },
            RingColor with { A = 0.16f }, unshaded: true);
        floor.Position = new Vector3(0f, 0.04f, 0f);

        for (int i = 0; i < 7; i++)
        {
            float angle = random.RandfRange(0f, Mathf.Tau);
            float distance = i == 0 ? 0f : random.RandfRange(0.45f, 1.1f);
            float size = random.RandfRange(0.45f, 0.75f);
            var mound = AddMesh(new SphereMesh { Radius = size, Height = size * 1.4f, RadialSegments = 10, Rings = 5 }, LeafColor);
            mound.Position = new Vector3(Mathf.Cos(angle) * distance, size * 0.55f, Mathf.Sin(angle) * distance);
        }

        for (int i = 0; i < 18; i++)
        {
            float angle = random.RandfRange(0f, Mathf.Tau);
            float distance = random.RandfRange(0.2f, 1.1f);
            float height = random.RandfRange(0.3f, 0.6f);
            var thorn = AddMesh(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.06f, Height = height, RadialSegments = 5 }, ThornColor);
            thorn.Position = new Vector3(Mathf.Cos(angle) * distance, 0.5f + height * 0.3f, Mathf.Sin(angle) * distance);
            // 바깥으로 기울어 삐죽 솟은 가시.
            thorn.RotationDegrees = new Vector3(Mathf.Sin(angle) * 35f, 0f, -Mathf.Cos(angle) * 35f);
        }
    }

    private MeshInstance3D AddMesh(Mesh mesh, Color color, bool unshaded = false)
    {
        var material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.9f };
        if (unshaded)
        {
            material.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            material.CullMode = BaseMaterial3D.CullModeEnum.Disabled;
        }
        if (color.A < 1f)
            material.Transparency = BaseMaterial3D.TransparencyEnum.Alpha;

        var instance = new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(instance);
        return instance;
    }

    public override void _PhysicsProcess(double delta)
    {
        _player ??= GetTree().GetFirstNodeInGroup("player") as Node3D;
        if (_player is null || !IsInsideRange(_player.GlobalPosition))
            return;

        _playerHealth ??= _player.GetNodeOrNull<PlayerHealth>("Health");
        if (_playerHealth is null || _playerHealth.IsDead)
            return;

        if (!_playerHealth.IsPoisoned)
        {
            double now = _gameManager.BattleElapsedSeconds;
            if (now < _lastNoticeBattleSeconds)
                _lastNoticeBattleSeconds = double.NegativeInfinity;
            if (now - _lastNoticeBattleSeconds >= NoticeIntervalSeconds)
            {
                _lastNoticeBattleSeconds = now;
                GetNode<NoticeCenter>("/root/NoticeCenter").Push("독가시 덤불에 찔렸습니다! 중독", NoticeCenter.WarningColor);
            }
        }

        _playerHealth.ApplyPoison(PoisonBush.DamagePerSecond, PoisonBush.DurationSeconds);
    }

    private bool IsInsideRange(Vector3 position)
    {
        Vector3 offset = position - GlobalPosition;
        if (Mathf.Abs(offset.Y) > MaxVerticalReach)
            return false;
        return new Vector2(offset.X, offset.Z).Length() <= Radius;
    }
}
