using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 총구에서 짧게 터져 나오는 섬광 이펙트 — 크고 부드러운 광원(Glow)과 또렷한 별
/// 모양 코어(Spark)를 가산 혼합(AdditiveBillboardMaterial)으로 겹쳐 스케일/알파를
/// 짧게 페이드 인아웃한다. MuzzleFlashEffectSpawner가 총구(MuzzlePoint) 자식으로
/// 붙여 스폰하므로 총이 반동/이동으로 움직여도 화염이 같이 따라온다.
/// </summary>
public partial class MuzzleFlashEffect : Node3D
{
    [Export] public float Duration = 0.12f;
    [Export] public NodePath GlowPath = "Glow";
    [Export] public NodePath SparkPath = "Spark";

    /// <summary>발사마다 새로 만들지 않고 캐싱된 머티리얼을 인스턴스별로
    /// Duplicate해서 쓴다 — 알파 페이드가 인스턴스마다 독립적이어야 해서 공유는
    /// 못 하고 복제본을 쓴다.</summary>
    private static StandardMaterial3D? _glowMaterialTemplate;
    private static StandardMaterial3D? _sparkMaterialTemplate;

    /// <summary>최종 스케일 배율 — 1(기본 발사)보다 크면 화염이 더 커 보인다.
    /// 차지 공격/산탄 난사처럼 "더 돋보여야" 하는 발사가 MuzzleFlashEffectSpawner를
    /// 통해 스폰 직후(AddChild 전, _Ready가 돌기 전) SetScale로 지정한다.</summary>
    private float _scale = 1f;

    public void SetScale(float scale) => _scale = Mathf.Max(0.1f, scale);

    public override void _Ready()
    {
        var glow = GetNode<MeshInstance3D>(GlowPath);
        var spark = GetNode<MeshInstance3D>(SparkPath);

        _glowMaterialTemplate ??= AdditiveBillboardMaterial.Build(PlaceholderSprite.MuzzleGlowTexture);
        _sparkMaterialTemplate ??= AdditiveBillboardMaterial.Build(PlaceholderSprite.MuzzleFlashTexture);
        var glowMaterial = (StandardMaterial3D)_glowMaterialTemplate.Duplicate();
        var sparkMaterial = (StandardMaterial3D)_sparkMaterialTemplate.Duplicate();

        // 가산 혼합(Add)이라 albedo_color를 1보다 밝게 주면 실제로 더 쨍하고 하얗게
        // 타오르는 것처럼 보인다 — 크기만 키우면 "커진 흐릿한 빛" 정도로만 보여
        // 차지/난사 강화가 잘 안 보인다는 피드백이 있어서(색까지 같이 밝힌다).
        float brightness = Mathf.Min(2.2f, _scale);
        glowMaterial.AlbedoColor = new Color(brightness, brightness, brightness, 1f);
        sparkMaterial.AlbedoColor = new Color(brightness, brightness, brightness, 1f);
        glow.MaterialOverride = glowMaterial;
        spark.MaterialOverride = sparkMaterial;

        // 별 코어를 매 발사마다 다른 각도로 돌려 반복돼 보이지 않게 한다.
        spark.RotationDegrees = new Vector3(0f, 0f, (float)GD.RandRange(0.0, 360.0));

        glow.Scale = Vector3.Zero;
        spark.Scale = Vector3.Zero;

        // 크기뿐 아니라 살짝 더 오래 남아야("돋보임") 확실히 강해 보인다 — 다만
        // 스케일이 아무리 커져도 화면에 너무 오래 눌어붙지 않도록 1.6배로 캡.
        float duration = Duration * Mathf.Min(1.6f, _scale);
        Vector3 targetScale = Vector3.One * _scale;

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", targetScale, duration * 0.5)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(spark, "scale", targetScale, duration * 0.3)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glowMaterial, "albedo_color:a", 0f, duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenProperty(sparkMaterial, "albedo_color:a", 0f, duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(QueueFree)).SetDelay(duration);
    }
}
