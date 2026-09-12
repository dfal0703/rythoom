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

    public override void _Ready()
    {
        var glow = GetNode<MeshInstance3D>(GlowPath);
        var spark = GetNode<MeshInstance3D>(SparkPath);

        _glowMaterialTemplate ??= AdditiveBillboardMaterial.Build(PlaceholderSprite.MuzzleGlowTexture);
        _sparkMaterialTemplate ??= AdditiveBillboardMaterial.Build(PlaceholderSprite.MuzzleFlashTexture);
        var glowMaterial = (StandardMaterial3D)_glowMaterialTemplate.Duplicate();
        var sparkMaterial = (StandardMaterial3D)_sparkMaterialTemplate.Duplicate();
        glow.MaterialOverride = glowMaterial;
        spark.MaterialOverride = sparkMaterial;

        // 별 코어를 매 발사마다 다른 각도로 돌려 반복돼 보이지 않게 한다.
        spark.RotationDegrees = new Vector3(0f, 0f, (float)GD.RandRange(0.0, 360.0));

        glow.Scale = Vector3.Zero;
        spark.Scale = Vector3.Zero;

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(glow, "scale", Vector3.One, Duration * 0.5)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(spark, "scale", Vector3.One, Duration * 0.3)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(glowMaterial, "albedo_color:a", 0f, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenProperty(sparkMaterial, "albedo_color:a", 0f, Duration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenCallback(Callable.From(QueueFree)).SetDelay(Duration);
    }
}
