using Godot;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 충격탄 스킬 강화 "블랙홀"이 충격파 자리에 남기는 필드. Spec.DurationSeconds 동안 Spec.Radius 안의
/// "monster"를 중심으로 계속 끌어당기고(Enemy.Pull — 무적을 걸지 않는다) Spec.TickIntervalSeconds마다
/// 지속 피해(DamageSources.BlackHole)를 주며, 시간이 다 되면 사라진다. Spec.CollapseRadius가 0보다
/// 크면 사라지는 순간 그 반경 안에 폭발이 일어난다. 피해량은 산탄 한 번 분량(volleyDamage)에
/// Spec의 배율을 곱해 정한다.
///
/// 끌어당김은 Enemy.PullDuration(0.5초)보다 훨씬 짧은 주기(PullScanIntervalFrames)로 갱신해서
/// 필드 안에서는 끊기지 않고 필드를 벗어나면 곧 풀린다. 지속 피해도 같은 순회에서 처리한다. 시간은
/// _PhysicsProcess의 delta를 누적해서 세므로 일시정지 중에는 같이 멈춘다.
///
/// 외형은 코드로 만든다 — 검은 코어 구체, 비스듬히 도는 강착 원반, 바깥에서 중심으로 계속
/// 수축하는 흡입 고리 둘(서로 반 주기 어긋남)로 "빨아들이는 범위"를 보여준다.
/// </summary>
public partial class BlackHoleField : Node3D
{
    private const string MonsterGroup = "monster";

    [Export] public float CoreRadius = 0.55f;
    [Export] public float FadeInSeconds = 0.2f;
    [Export] public float FadeOutSeconds = 0.35f;
    [Export] public int PullScanIntervalFrames = 3;
    [Export] public float DiskSpinRadiansPerSecond = 3.5f;
    [Export] public float DiskTiltDegrees = 18f;
    [Export] public float RingCycleSeconds = 0.9f;
    [Export] public float RingMaxAlpha = 0.5f;
    [Export] public Color CoreColor = new(0f, 0f, 0f, 1f);
    [Export] public Color GlowColor = new(0.55f, 0.2f, 0.95f, 0.35f);
    [Export] public Color DiskColor = new(0.8f, 0.4f, 1f, 0.9f);
    [Export] public Color RingColor = new(0.75f, 0.5f, 1f, 1f);

    private BlackHoleSpec _spec;
    private double _volleyDamage;
    private string _weaponId = "";
    private double _elapsed;
    private double _tickTimer;
    private int _frameCounter;
    private bool _finished;

    private MeshInstance3D _core = null!;
    private MeshInstance3D _glow = null!;
    private MeshInstance3D _disk = null!;
    private readonly MeshInstance3D[] _rings = new MeshInstance3D[2];
    private readonly StandardMaterial3D[] _ringMaterials = new StandardMaterial3D[2];

    /// <summary>volleyDamage는 산탄 한 번 분량의 피해(산탄 강화 배율 포함) — 지속 피해와 붕괴 폭발의 기준.
    /// 붕괴 폭발은 weaponId를 싣는다.</summary>
    public void Configure(BlackHoleSpec spec, double volleyDamage, string weaponId)
    {
        _spec = spec;
        _volleyDamage = volleyDamage;
        _weaponId = weaponId;
    }

    public override void _Ready()
    {
        _core = CreateMesh(new SphereMesh { Radius = CoreRadius, Height = CoreRadius * 2f }, CoreColor);
        _glow = CreateMesh(new SphereMesh { Radius = CoreRadius * 1.5f, Height = CoreRadius * 3f }, GlowColor);
        _disk = CreateMesh(new TorusMesh { InnerRadius = CoreRadius * 1.15f, OuterRadius = CoreRadius * 2.6f }, DiskColor);
        _disk.RotationDegrees = new Vector3(DiskTiltDegrees, 0f, 0f);

        for (int i = 0; i < _rings.Length; i++)
        {
            _rings[i] = CreateMesh(new TorusMesh { InnerRadius = 0.96f, OuterRadius = 1f }, RingColor);
            _ringMaterials[i] = (StandardMaterial3D)_rings[i].MaterialOverride;
        }

        UpdateVisuals();
    }

    private MeshInstance3D CreateMesh(Mesh mesh, Color color)
    {
        var instance = new MeshInstance3D
        {
            Mesh = mesh,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                Transparency = color.A < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                AlbedoColor = color,
            },
        };
        AddChild(instance);
        return instance;
    }

    public override void _Process(double delta) => UpdateVisuals();

    public override void _PhysicsProcess(double delta)
    {
        if (_finished)
            return;

        _elapsed += delta;
        _tickTimer += delta;
        if (_elapsed >= _spec.DurationSeconds)
        {
            Finish();
            return;
        }

        _frameCounter++;
        if (_frameCounter < PullScanIntervalFrames)
            return;
        _frameCounter = 0;
        PullAndDamageMonsters();
    }

    /// <summary>반경 안 몬스터를 끌어당기고, 틱 간격이 찼으면 지속 피해도 한 번 준다.</summary>
    private void PullAndDamageMonsters()
    {
        bool tick = _spec.TickIntervalSeconds > 0.0 && _tickTimer >= _spec.TickIntervalSeconds;
        if (tick)
            _tickTimer -= _spec.TickIntervalSeconds;
        double tickDamage = _volleyDamage * _spec.TickBlastMultiplier;

        Vector3 center = GlobalPosition;
        foreach (Node node in GetTree().GetNodesInGroup(MonsterGroup))
        {
            if (node is not Enemy enemy)
                continue;
            if (HorizontalDistance(enemy.GlobalPosition, center) > _spec.Radius)
                continue;

            enemy.Pull(center, (float)_spec.PullSpeed, grantInvincibility: false);
            if (tick && tickDamage > 0.0)
                enemy.TakeDamage(tickDamage, DamageSources.BlackHole);
        }
    }

    private void Finish()
    {
        _finished = true;

        if (_spec.CollapseRadius > 0.0)
        {
            Vector3 center = GlobalPosition;
            foreach (Node node in GetTree().GetNodesInGroup(MonsterGroup))
            {
                if (node is not Node3D target || target is not IDamageable damageable)
                    continue;
                if (HorizontalDistance(target.GlobalPosition, center) > _spec.CollapseRadius)
                    continue;

                damageable.TakeDamage(_volleyDamage * _spec.CollapseBlastMultiplier, _weaponId);
            }
            ExplosionEffectSpawner.Spawn(this, center, (float)_spec.CollapseRadius);
        }

        QueueFree();
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b) =>
        new Vector2(a.X - b.X, a.Z - b.Z).Length();

    /// <summary>코어/원반은 시작과 끝에서 부드럽게 커지고 줄어든다(Envelope). 흡입 고리는 바깥 반경에서
    /// 코어 근처까지 수축하며 옅어지고, 두 고리가 반 주기씩 어긋나 항상 어딘가가 빨려 들어가는 중이다.</summary>
    private void UpdateVisuals()
    {
        if (_core is null)
            return;

        float envelope = Envelope();
        _core.Scale = Vector3.One * envelope;
        _glow.Scale = Vector3.One * envelope;
        _disk.Scale = Vector3.One * envelope;
        _disk.Rotation = new Vector3(_disk.Rotation.X, (float)(_elapsed * DiskSpinRadiansPerSecond), _disk.Rotation.Z);

        for (int i = 0; i < _rings.Length; i++)
        {
            double cycle = _elapsed / RingCycleSeconds + i * 0.5;
            float phase = (float)(cycle - Mathf.Floor(cycle));
            float scale = Mathf.Lerp((float)_spec.Radius, CoreRadius * 2.6f, phase);
            _rings[i].Scale = new Vector3(scale, 1f, scale);

            Color color = _ringMaterials[i].AlbedoColor;
            color.A = Mathf.Sin(phase * Mathf.Pi) * RingMaxAlpha * envelope;
            _ringMaterials[i].AlbedoColor = color;
        }
    }

    private float Envelope()
    {
        float fadeIn = FadeInSeconds > 0f ? Mathf.Clamp((float)(_elapsed / FadeInSeconds), 0f, 1f) : 1f;
        float fadeOut = FadeOutSeconds > 0f
            ? Mathf.Clamp((float)((_spec.DurationSeconds - _elapsed) / FadeOutSeconds), 0f, 1f)
            : 1f;
        return Mathf.SmoothStep(0f, 1f, Mathf.Min(fadeIn, fadeOut));
    }
}
