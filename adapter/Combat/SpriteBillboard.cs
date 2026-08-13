using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// Sprite3D 하나에 카메라를 향하는 빌보드 아이콘 세팅(텍스처+색+빌보드 모드+최근접
/// 필터+무광)을 적용하는 공통 헬퍼. PlaceholderSprite의 임시 실루엣이든 실제
/// 픽셀아트든 상관없이, 화면에 붙는 2D 스프라이트라면 전부 같은 세팅을 쓴다 —
/// 원래 PlaceholderSprite.ApplyTo였던 걸, 실제 아트(나무/고블린)가 들어오면서
/// "placeholder 전용"이라는 이름이 더 이상 맞지 않아 분리했다.
/// </summary>
public static class SpriteBillboard
{
    /// <summary>modulate를 생략하면(null) 흰색 그대로 — 텍스처 자체에 색이 있는 실제
    /// 아트라면 보통 생략. billboard는 기본 Enabled(항상 카메라 정면) — 나무처럼
    /// 똑바로 서 있어야 하는 물체는 YBillboard로 넘길 것.</summary>
    public static void ApplyTo(Sprite3D icon, Texture2D texture, Color? modulate = null,
        BaseMaterial3D.BillboardModeEnum billboard = BaseMaterial3D.BillboardModeEnum.Enabled)
    {
        icon.Texture = texture;
        if (modulate is { } color)
            icon.Modulate = color;
        icon.Billboard = billboard;
        icon.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        icon.Shaded = false;
    }
}
