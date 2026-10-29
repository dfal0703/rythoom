using Godot;
using Rythoom.Adapter.Autoload;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 배틀맵에 흩어져 있는 보물 상자. 체력(MaxHealth)이 있어 플레이어의 공격으로 부숴야 하고, 체력이 다
/// 닳으면 사라지면서 GameManager.RequestItemChoice로 아이템을 받을지 말지 고르는 선택(시간이 멈춘다)을
/// 띄운다(더 줄 아이템이 없으면 경험치 오브를 대신 떨어뜨린다). 정적 물리 바디라 투사체(Projectile, IDamageable 물리 바디를 맞힘)에 맞고, damageable
/// 그룹에 있어 지뢰 폭발(ShotgunMine, 그룹 전체 거리 검사)에도 맞는다. 플레이어/몬스터는 막힌다(나무와 같은
/// 장애물).
///
/// 외형은 코드로 만든다 — 몸통/뚜껑/금속 띠/자물쇠. 맞으면 살짝 부풀었다 돌아오고, 한 번이라도 맞은
/// 뒤부터는 머리 위에 남은 체력 바(카메라를 향하는 스프라이트)가 보인다. 바 채움은 중앙 정렬 스프라이트의 RegionRect/Offset으로
/// 왼쪽 끝을 고정한 채 줄어든다.
/// </summary>
public partial class TreasureChest : StaticBody3D, IDamageable
{
    [Export] public double MaxHealth = 240.0;
    [Export] public Vector3 BodySize = new(1.2f, 0.9f, 0.9f);
    [Export] public float BarWidth = 1.4f;
    [Export] public float BarHeight = 0.14f;
    [Export] public float BarY = 1.55f;
    [Export] public float HitPulseScale = 1.12f;
    [Export] public float HitPulseSeconds = 0.12f;
    /// <summary>더 줄 아이템이 없어 아이템 대신 떨어뜨리는 경험치 오브의 값.</summary>
    [Export] public double FallbackExperience = 10.0;

    private static readonly Color BodyColor = new(0.42f, 0.26f, 0.11f);
    private static readonly Color LidColor = new(0.5f, 0.31f, 0.13f);
    private static readonly Color GoldColor = new(0.95f, 0.78f, 0.2f);
    private static Texture2D? _barTexture;

    /// <summary>바 텍스처 한 변의 픽셀 수 — 채움 스프라이트의 RegionRect/Offset 계산 단위.</summary>
    private const int BarTexturePixels = 4;

    private GameManager _gameManager = null!;
    private double _health;
    private bool _opened;
    private Node3D _visual = null!;
    private Node3D _bar = null!;
    private Sprite3D _barFill = null!;
    private Tween? _pulse;

    public double Health => _health;
    public bool Opened => _opened;

    public override void _Ready()
    {
        AddToGroup("damageable");
        AddToGroup("treasure_chest");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _health = MaxHealth;

        AddChild(new CollisionShape3D
        {
            Shape = new BoxShape3D { Size = BodySize },
            Position = new Vector3(0f, BodySize.Y / 2f, 0f),
        });

        BuildVisuals();
        BuildHealthBar();
    }

    private void BuildVisuals()
    {
        _visual = new Node3D();
        AddChild(_visual);

        AddBox(_visual, new Vector3(1.1f, 0.5f, 0.8f), new Vector3(0f, 0.25f, 0f), BodyColor);
        AddBox(_visual, new Vector3(1.1f, 0.28f, 0.8f), new Vector3(0f, 0.64f, 0f), LidColor);
        AddBox(_visual, new Vector3(0.12f, 0.84f, 0.84f), new Vector3(-0.33f, 0.42f, 0f), GoldColor, metallic: true);
        AddBox(_visual, new Vector3(0.12f, 0.84f, 0.84f), new Vector3(0.33f, 0.42f, 0f), GoldColor, metallic: true);

        var lockMesh = new MeshInstance3D
        {
            Mesh = new SphereMesh { Radius = 0.09f, Height = 0.18f },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = GoldColor, Metallic = 0.8f, Roughness = 0.35f },
            Position = new Vector3(0f, 0.55f, 0.42f),
        };
        _visual.AddChild(lockMesh);
    }

    private static void AddBox(Node3D parent, Vector3 size, Vector3 position, Color color, bool metallic = false)
    {
        parent.AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = color,
                Metallic = metallic ? 0.8f : 0f,
                Roughness = metallic ? 0.35f : 0.85f,
            },
            Position = position,
        });
    }

    private void BuildHealthBar()
    {
        _barTexture ??= CreateBarTexture();
        _bar = new Node3D { Position = new Vector3(0f, BarY, 0f), Visible = false };
        AddChild(_bar);

        float pixelSize = BarWidth / BarTexturePixels;
        var background = CreateBarSprite(new Color(0f, 0f, 0f, 0.65f), pixelSize, renderPriority: 0);
        background.Scale = new Vector3(1.06f, BarHeight / BarWidth * 1.5f, 1f);
        _bar.AddChild(background);

        _barFill = CreateBarSprite(new Color(0.95f, 0.78f, 0.2f, 1f), pixelSize, renderPriority: 1);
        _bar.AddChild(_barFill);
        UpdateHealthBar();
    }

    private Sprite3D CreateBarSprite(Color color, float pixelSize, int renderPriority)
    {
        var sprite = new Sprite3D
        {
            Texture = _barTexture,
            PixelSize = pixelSize,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            Modulate = color,
            Shaded = false,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
            RenderPriority = renderPriority,
        };
        // 가로 BarTexturePixels칸 × 세로 BarTexturePixels칸 정사각 텍스처를 세로로 BarHeight만 되도록 눌러 쓴다.
        sprite.Scale = new Vector3(1f, BarHeight / BarWidth, 1f);
        return sprite;
    }

    private static Texture2D CreateBarTexture()
    {
        var image = Image.CreateEmpty(BarTexturePixels, BarTexturePixels, false, Image.Format.Rgba8);
        image.Fill(Colors.White);
        return ImageTexture.CreateFromImage(image);
    }

    private void UpdateHealthBar()
    {
        float ratio = Mathf.Clamp((float)(_health / MaxHealth), 0f, 1f);
        float regionWidth = BarTexturePixels * ratio;
        _barFill.Visible = regionWidth > 0.01f;
        if (!_barFill.Visible)
            return;

        _barFill.RegionEnabled = true;
        _barFill.RegionRect = new Rect2(0f, 0f, regionWidth, BarTexturePixels);
        // 중앙 정렬 스프라이트의 왼쪽 끝을 배경 왼쪽 끝(-BarTexturePixels/2)에 고정한다.
        _barFill.Offset = new Vector2(-(BarTexturePixels - regionWidth) / 2f, 0f);
    }

    public void TakeDamage(double amount, string elementId)
    {
        if (_opened || amount <= 0.0)
            return;

        _health -= amount;
        DamageNumberSpawner.Spawn(this, GlobalPosition + Vector3.Up * (BarY + 0.2f), amount, elementId);
        _bar.Visible = true;
        UpdateHealthBar();
        PlayHitPulse();

        if (_health <= 0.0)
            Open();
    }

    private void PlayHitPulse()
    {
        _pulse?.Kill();
        _visual.Scale = Vector3.One * HitPulseScale;
        _pulse = CreateTween();
        _pulse.TweenProperty(_visual, "scale", Vector3.One, HitPulseSeconds)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
    }

    /// <summary>부서졌을 때 — 먼지 이펙트를 남기고 사라지면서 아이템을 받을지 고르는 선택을 띄운다(받을
    /// 아이템이 없으면 경험치 오브). 충돌은 즉시 끈다(QueueFree 전에 같은 프레임에 또 맞아도 두 번 열리지
    /// 않게 _opened도 건다).</summary>
    private void Open()
    {
        _opened = true;
        CollisionLayer = 0;
        CollisionMask = 0;

        Vector3 center = GlobalPosition + Vector3.Up * 0.5f;
        EnemyDeathEffectSpawner.Spawn(this, center);
        QueueFree();

        if (_gameManager.RequestItemChoice())
            return;

        GetNode<NoticeCenter>("/root/NoticeCenter").Push("더 얻을 수 있는 아이템이 없습니다.", NoticeCenter.InfoColor);
        ExperienceOrb.Spawn(this, center, FallbackExperience);
    }
}
