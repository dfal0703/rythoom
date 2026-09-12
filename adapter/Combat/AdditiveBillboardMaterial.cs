using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 가산 혼합(Additive) 빌보드 머티리얼 생성 — Glow/Bloom이 꺼진 이 프로젝트
/// 환경에서 emission만으로는 실제로 안 밝아지므로(색만 진해짐), BlendMode.Add로
/// 밝은 픽셀이 배경에 그대로 더해지게 한다. MuzzleFlashEffect(총구 화염)와
/// ShotgunViewModel(강화 단계 불꽃)이 공용으로 쓴다.
/// </summary>
public static class AdditiveBillboardMaterial
{
    /// <summary>noDepthTest는 총 모델처럼 가까운 지오메티리와 겹치는 일회성
    /// 이펙트에서만 켠다(총구 화염) — 총 자체에 계속 붙어있는 장식(강화 불꽃)은
    /// 다른 부품에 가려질 수 있어야 하므로 꺼둔다.</summary>
    public static StandardMaterial3D Build(Texture2D texture, bool noDepthTest = true) => new()
    {
        AlbedoTexture = texture,
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        BlendMode = BaseMaterial3D.BlendModeEnum.Add,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
        BillboardMode = BaseMaterial3D.BillboardModeEnum.Enabled,
        NoDepthTest = noDepthTest,
    };
}
