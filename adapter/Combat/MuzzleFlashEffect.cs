using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 총구에서 짧게 터져 나오는 섬광 — 실제 FPS들의 총구 화염 기법 두 가지를 참고했다.
/// 1) 가산 혼합(Additive blend): 이 프로젝트 환경엔 Glow/Bloom이 꺼져 있어서
///    emission_energy를 아무리 올려도 그냥 색이 진해질 뿐 실제로 밝아 보이진
///    않는다 — 대신 BlendMode.Add를 쓰면 알파 블렌딩과 달리 밝은 픽셀이 배경 위에
///    그대로 더해져서, glow 없이도 "빛"처럼 보인다.
/// 2) 크고 부드러운 광원 + 그 위의 또렷한 별 모양 코어, 2겹 구성 — 실제 총구화염
///    사진도 불꽃 하나만 있는 게 아니라 그 주위로 넓게 번지는 부드러운 빛무리가
///    함께 보인다.
///
/// Sprite3D 대신 QuadMesh + StandardMaterial3D를 직접 구성하는 이유: Sprite3D는
/// 내부적으로 자기 머티리얼을 관리해서 BlendMode를 못 바꾸지만, ExplosionEffect와
/// 같은 패턴(MeshInstance3D + 직접 만든 StandardMaterial3D)이면 가산 혼합을 켤 수
/// 있다. NoDepthTest도 켜서 총 모델 지오메트리와 가까이 겹쳐도 안 잘리게 한다.
///
/// 스포너(MuzzleFlashEffectSpawner)가 이 씬을 총구(MuzzlePoint)의 "자식"으로 붙여서
/// 스폰한다 — 예전엔 스폰 순간의 월드 좌표에 고정해뒀는데, 그러면 발사 직후
/// 플레이어가 움직이는 동안 총구가 화면 안에서 계속 움직여도 화염은 그 자리에
/// 남아 뒤처져 보이는 문제가 있었다. 자식으로 붙이면 카메라/반동 애니메이션과
/// 완전히 같이 움직인다.
/// </summary>
public partial class MuzzleFlashEffect : Node3D
{
    [Export] public float Duration = 0.12f;
    [Export] public NodePath GlowPath = "Glow";
    [Export] public NodePath SparkPath = "Spark";

    // 발사마다(연사 시 초당 여러 번) 새로 굽는 대신, 머티리얼 두 장을 한 번만 만들어
    // 캐싱해두고 인스턴스마다 Duplicate()만 한다 — PlaceholderSprite의 텍스처 캐싱과
    // 같은 이유. albedo_color:a를 인스턴스별로 따로 페이드해야 해서 공유는 못 하고
    // 복제본을 쓴다.
    private static StandardMaterial3D? _glowMaterialTemplate;
    private static StandardMaterial3D? _sparkMaterialTemplate;

    public override void _Ready()
    {
        var glow = GetNode<MeshInstance3D>(GlowPath);
        var spark = GetNode<MeshInstance3D>(SparkPath);

        _glowMaterialTemplate ??= BuildAdditiveMaterial(PlaceholderSprite.MuzzleGlowTexture);
        _sparkMaterialTemplate ??= BuildAdditiveMaterial(PlaceholderSprite.MuzzleFlashTexture);
        var glowMaterial = (StandardMaterial3D)_glowMaterialTemplate.Duplicate();
        var sparkMaterial = (StandardMaterial3D)_sparkMaterialTemplate.Duplicate();
        glow.MaterialOverride = glowMaterial;
        spark.MaterialOverride = sparkMaterial;

        // 발사마다 별 코어를 살짝 다른 각도로 돌려서 매번 똑같아 보이지 않게 한다
        // (부드러운 원형인 Glow는 회전해도 티가 안 나 그대로 둠).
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

    private static StandardMaterial3D BuildAdditiveMaterial(Texture2D texture) => new()
    {
        AlbedoTexture = texture,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
        NoDepthTest = true,
    };
}
