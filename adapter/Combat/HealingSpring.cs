using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Interaction;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 배틀맵에 흩어져 있는 체력 회복의 샘 — 일회용이다. 조준선을 샘에 대고 상호작용 키(F)를 누르면 체력을 최대치까지
/// 모두 회복하고, 그 뒤로는 마른 샘이 되어 다시 쓸 수 없다. 체력이 이미 가득 차 있으면 쓸 수 없다(헛되이 소모되지
/// 않게 CanInteract가 false이고 안내창이 이유를 보여준다). 감지/입력은 PlayerInteraction(공용 로직, 제단·포탈과
/// 공유)에 맡긴다.
///
/// 외형은 코드로 만든다 — 돌 수조와 푸른 물, 샘이 차지하는 자리를 보여주는 바닥 고리, 물 위로 솟는 작은 물방울.
/// 쓰고 나면 물과 고리가 잿빛으로 식고 물방울이 사라진다. 맵 신호(빛기둥)는 두지 않는다.
/// </summary>
public partial class HealingSpring : Node3D, IInteractable
{
    public const string Group = "healing_spring";

    [Export] public float Radius = 3f;
    [Export] public Color WaterColor = new(0.3f, 0.85f, 0.9f, 1f);
    [Export] public Color DriedColor = new(0.5f, 0.5f, 0.52f, 1f);

    private const int DropletCount = 4;
    private static readonly Color BasinColor = new(0.36f, 0.37f, 0.4f, 1f);

    private GameManager _gameManager = null!;
    private PlayerHealth? _playerHealth;
    private float _time;

    private MeshInstance3D _water = null!;
    private MeshInstance3D _ring = null!;
    private StandardMaterial3D _waterMaterial = null!;
    private StandardMaterial3D _ringMaterial = null!;
    private StandardMaterial3D _dropletMaterial = null!;
    private readonly MeshInstance3D[] _droplets = new MeshInstance3D[DropletCount];

    /// <summary>이미 써서 말랐는지.</summary>
    public bool Used { get; private set; }

    public string InteractionName => "체력 회복의 샘";

    public bool CanInteract => !Used && IsMissingHealth();

    public string? StatusLabel => Used ? "이미 사용함" : IsMissingHealth() ? "체력을 모두 회복" : "체력이 가득 참";

    /// <summary>조준 판정은 물 위로 솟는 물방울 높이쯤을 기준으로 한다 — 바닥 기준이면 샘 바로 앞에서 땅을 내려다봐야 한다.</summary>
    public Vector3 InteractionOffset => new(0f, 1.0f, 0f);

    public override void _Ready()
    {
        AddToGroup("interactable");
        AddToGroup(Group);
        _gameManager = GetNode<GameManager>("/root/GameManager");
        BuildVisuals();
        UpdateVisuals(0f);
    }

    private bool IsMissingHealth()
    {
        if (_playerHealth is null && GetTree().GetFirstNodeInGroup("player") is Node3D player)
            _playerHealth = player.GetNodeOrNull<PlayerHealth>("Health");
        return _playerHealth is { IsDead: false } health && health.CurrentHealth < health.MaxHealth;
    }

    /// <summary>체력을 최대치까지 모두 채우고 샘을 말린다.</summary>
    public void Interact()
    {
        if (!CanInteract || _playerHealth is null)
            return;

        _playerHealth.Heal(_playerHealth.MaxHealth - _playerHealth.CurrentHealth);
        Used = true;
        GetNode<NoticeCenter>("/root/NoticeCenter").Push("회복의 샘 : 체력을 모두 회복했습니다.", NoticeCenter.QuestCompleteColor);
    }

    private void BuildVisuals()
    {
        _ringMaterial = CreateMaterial(WaterColor with { A = 0.8f });
        _ring = CreateMesh(new TorusMesh { InnerRadius = Radius - 0.12f, OuterRadius = Radius }, _ringMaterial);
        _ring.Position = new Vector3(0f, 0.07f, 0f);
        _ring.Scale = new Vector3(1f, 0.25f, 1f);

        CreateMesh(new CylinderMesh { TopRadius = 1.15f, BottomRadius = 1.25f, Height = 0.6f },
            new StandardMaterial3D { AlbedoColor = BasinColor, Roughness = 0.9f }).Position = new Vector3(0f, 0.3f, 0f);

        _waterMaterial = CreateMaterial(WaterColor with { A = 0.75f });
        _water = CreateMesh(new CylinderMesh { TopRadius = 0.95f, BottomRadius = 0.95f, Height = 0.04f, RadialSegments = 32 }, _waterMaterial);
        _water.Position = new Vector3(0f, 0.64f, 0f);

        _dropletMaterial = CreateMaterial(WaterColor with { A = 0.9f });
        for (int i = 0; i < DropletCount; i++)
            _droplets[i] = CreateMesh(new SphereMesh { Radius = 0.07f, Height = 0.14f, RadialSegments = 6, Rings = 3 }, _dropletMaterial);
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

    public override void _Process(double delta)
    {
        UpdateVisuals((float)delta);
    }

    private void UpdateVisuals(float delta)
    {
        if (_water is null)
            return;

        _time += delta;
        Color tint = Used ? DriedColor : WaterColor;
        float alpha = Used ? 0.25f : 0.75f;

        _waterMaterial.AlbedoColor = tint with { A = alpha };
        _ringMaterial.AlbedoColor = tint with { A = Used ? 0.2f : 0.8f };
        _dropletMaterial.AlbedoColor = tint with { A = Used ? 0f : 0.9f };

        for (int i = 0; i < DropletCount; i++)
        {
            _droplets[i].Visible = !Used;
            if (Used)
                continue;

            float phase = Mathf.PosMod(_time * 0.5f + i / (float)DropletCount, 1f);
            float angle = _time * 0.8f + i * Mathf.Tau / DropletCount;
            float spread = 0.45f * (1f - phase * 0.5f);
            _droplets[i].Position = new Vector3(Mathf.Cos(angle) * spread, 0.68f + phase * 0.9f, Mathf.Sin(angle) * spread);
        }
    }
}
