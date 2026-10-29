using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 배틀맵에 흩어져 있는 스탯 제단. 플레이어가 반경(Radius) 안에 서 있는 동안 충전량이 차오르고,
/// ChargeSeconds만큼 채우면 활성화되어 GameManager.RequestStatChoice로 스탯 3지선다를 연다.
/// 활성화는 한 번뿐이다(제단은 쓰고 나면 회색으로 식는다). 범위를 벗어나면 충전량이 DrainRate배
/// 속도로 줄어든다 — 잠깐 밀려나도 처음부터 다시 하지는 않지만 오래 비우면 사라진다.
///
/// 외형은 코드로 만든다 — 바닥에 범위를 보여주는 고리와, 충전량만큼 중심에서 차오르는 원판, 받침과
/// 회전하는 수정. 충전될수록 수정이 빨리 돈다. 시간은 _PhysicsProcess의 delta 누적이라 일시정지
/// 중에는 같이 멈춘다.
/// </summary>
public partial class StatAltar : Node3D
{
    [Export] public float Radius = 3.5f;
    [Export] public float ChargeSeconds = 6f;
    [Export] public float DrainRate = 0.5f;
    /// <summary>이 높이 차(m) 이상 위/아래에 있으면 범위 안으로 치지 않는다 — 절벽 위/아래에서 평면
    /// 거리만 맞아 충전되는 걸 막는다.</summary>
    [Export] public float MaxVerticalReach = 3f;
    [Export] public float CrystalHeight = 1.8f;
    [Export] public float CrystalBaseSpinRadiansPerSecond = 1.2f;
    [Export] public float CrystalChargedSpinRadiansPerSecond = 7f;
    [Export] public float CrystalBobAmplitude = 0.15f;
    [Export] public Color ActiveColor = new(0.4f, 0.78f, 1f, 1f);
    [Export] public Color UsedColor = new(0.5f, 0.5f, 0.55f, 1f);

    private static readonly Color PillarColor = new(0.13f, 0.16f, 0.24f, 1f);

    private GameManager _gameManager = null!;
    private Node3D? _player;

    private MeshInstance3D _ring = null!;
    private MeshInstance3D _fill = null!;
    private MeshInstance3D _crystal = null!;
    private StandardMaterial3D _ringMaterial = null!;
    private StandardMaterial3D _fillMaterial = null!;
    private StandardMaterial3D _crystalMaterial = null!;

    private float _spin;
    private float _bobPhase;

    /// <summary>지금까지 쌓인 충전량(초, 0 ~ ChargeSeconds).</summary>
    public float Charge { get; private set; }

    /// <summary>이미 활성화되어 선택지를 열었는지.</summary>
    public bool Used { get; private set; }

    public float ChargeRatio => ChargeSeconds > 0f ? Mathf.Clamp(Charge / ChargeSeconds, 0f, 1f) : 1f;

    public override void _Ready()
    {
        AddToGroup(Groups.StatAltar);
        _gameManager = GetNode<GameManager>("/root/GameManager");
        BuildVisuals();
        UpdateVisuals(0f);
    }

    private void BuildVisuals()
    {
        _ringMaterial = CreateMaterial(ActiveColor with { A = 0.9f });
        _ring = CreateMesh(new TorusMesh { InnerRadius = Radius - 0.14f, OuterRadius = Radius }, _ringMaterial);
        _ring.Position = new Vector3(0f, 0.07f, 0f);
        _ring.Scale = new Vector3(1f, 0.25f, 1f);

        _fillMaterial = CreateMaterial(ActiveColor with { A = 0.28f });
        _fill = CreateMesh(new CylinderMesh { TopRadius = Radius - 0.14f, BottomRadius = Radius - 0.14f, Height = 0.02f, RadialSegments = 48 }, _fillMaterial);
        _fill.Position = new Vector3(0f, 0.05f, 0f);

        var pillar = CreateMesh(new CylinderMesh { TopRadius = 0.28f, BottomRadius = 0.42f, Height = 1.1f },
            new StandardMaterial3D { AlbedoColor = PillarColor, Roughness = 0.8f });
        pillar.Position = new Vector3(0f, 0.55f, 0f);

        _crystalMaterial = CreateMaterial(ActiveColor);
        _crystal = CreateMesh(new SphereMesh { Radius = 0.38f, Height = 0.76f, RadialSegments = 4, Rings = 2 }, _crystalMaterial);
        _crystal.Position = new Vector3(0f, CrystalHeight, 0f);
    }

    private MeshInstance3D CreateMesh(Mesh mesh, Material material)
    {
        var instance = new MeshInstance3D
        {
            Mesh = mesh,
            MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(instance);
        return instance;
    }

    private static StandardMaterial3D CreateMaterial(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        Transparency = color.A < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
        CullMode = BaseMaterial3D.CullModeEnum.Disabled,
        AlbedoColor = color,
    };

    public override void _PhysicsProcess(double delta)
    {
        if (Used)
            return;

        _player ??= GetTree().GetFirstNodeInGroup(Groups.Player) as Node3D;
        bool inside = _player is not null && IsInsideRange(_player.GlobalPosition);

        float step = (float)delta;
        Charge = inside
            ? Mathf.Min(ChargeSeconds, Charge + step)
            : Mathf.Max(0f, Charge - step * DrainRate);

        if (Charge >= ChargeSeconds)
            Activate();
    }

    private bool IsInsideRange(Vector3 position)
    {
        Vector3 offset = position - GlobalPosition;
        if (Mathf.Abs(offset.Y) > MaxVerticalReach)
            return false;
        return new Vector2(offset.X, offset.Z).Length() <= Radius;
    }

    private void Activate()
    {
        Used = true;
        _gameManager.RequestStatChoice();
    }

    public override void _Process(double delta)
    {
        UpdateVisuals((float)delta);
    }

    private void UpdateVisuals(float delta)
    {
        if (_crystal is null)
            return;

        float ratio = ChargeRatio;
        float fillScale = Mathf.Max(0.001f, ratio);
        _fill.Scale = new Vector3(fillScale, 1f, fillScale);

        if (Used)
        {
            SetColors(UsedColor);
            _crystal.Visible = false;
            _fill.Visible = false;
            return;
        }

        SetColors(ActiveColor);
        float spinSpeed = Mathf.Lerp(CrystalBaseSpinRadiansPerSecond, CrystalChargedSpinRadiansPerSecond, ratio);
        _spin += spinSpeed * delta;
        _bobPhase += delta * 2f;
        _crystal.Rotation = new Vector3(0f, _spin, 0f);
        _crystal.Position = new Vector3(0f, CrystalHeight + Mathf.Sin(_bobPhase) * CrystalBobAmplitude, 0f);
        _crystal.Scale = Vector3.One * (1f + 0.35f * ratio);
    }

    private void SetColors(Color color)
    {
        _ringMaterial.AlbedoColor = color with { A = 0.9f };
        _fillMaterial.AlbedoColor = color with { A = 0.28f };
        _crystalMaterial.AlbedoColor = color;
    }
}
