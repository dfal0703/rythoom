using Godot;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 로비용 테스트 타겟. "damageable" 그룹에 등록되어 PlayerCombat의 레이캐스트
/// 히트 판정 대상이 된다. 체력/사망 개념은 없음 — 로드아웃/타이밍 테스트용이라
/// 데미지를 받았다는 사실만 로그로 확인. 시각적으로는 3D 캡슐 대신 카메라를
/// 향하는 2D 실루엣 스프라이트(HD2D 방식)로 표시한다.
/// </summary>
public partial class SandbagDummy : StaticBody3D, IDamageable
{
    [Export] public NodePath IconPath = "Icon";

    public override void _Ready()
    {
        AddToGroup("damageable");
        SetupIcon();
    }

    private void SetupIcon()
    {
        if (!HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
            return;

        icon.Texture = PlaceholderSprite.BlobTexture;
        icon.Modulate = new Color(0.75f, 0.6f, 0.45f);
        icon.Billboard = BaseMaterial3D.BillboardModeEnum.Enabled;
        icon.TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest;
        icon.Shaded = false;
    }

    public void TakeDamage(double amount, string elementId)
    {
        GD.Print($"[Sandbag] {elementId} 피격 — {amount:F1} 데미지");
    }
}
