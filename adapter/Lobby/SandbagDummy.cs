using Godot;
using Rythoom.Adapter.Combat;

namespace Rythoom.Adapter.Lobby;

/// <summary>
/// 로비용 테스트 타겟. "damageable" 그룹에 등록되어 PlayerCombat의 레이캐스트
/// 히트 판정 대상이 된다. 체력/사망 개념은 없음 — 로드아웃/타이밍 테스트용이라
/// 데미지를 받았다는 사실만 로그로 확인. 시각적으로는 3D 캡슐 대신 카메라를
/// 향하는 2D 실루엣 스프라이트(HD2D 방식)로 표시한다. 맞을 때마다 잠깐 찌그러졌다
/// 튕겨 돌아오는 스쿼시 애니메이션으로 피격을 눈에 보이게 표현한다.
/// </summary>
public partial class SandbagDummy : StaticBody3D, IDamageable
{
    [Export] public NodePath IconPath = "Icon";
    [Export] public float SquashDuration = 0.06f;
    [Export] public float RecoverDuration = 0.24f;
    /// <summary>아이콘이 카메라를 향해 회전하는 최대 속도(도/초) — Enemy와 같은
    /// 이유로 네이티브 Billboard=Enabled 대신 Disabled + 매 프레임
    /// SpriteBillboard.RotateTowardCamera로 직접 갱신한다.</summary>
    [Export] public float IconBillboardMaxDegreesPerSecond = 240f;
    /// <summary>카메라가 위/아래에 있을 때 아이콘이 상하로 기울어질 수 있는 최대
    /// 각도 — Enemy.IconBillboardMaxPitchDegrees와 같은 이유.</summary>
    [Export] public float IconBillboardMaxPitchDegrees = 10f;

    private HitSquashEffect _hitSquash = null!;
    private Sprite3D? _icon;

    public override void _Ready()
    {
        AddToGroup(Groups.Damageable);
        SetupIcon();
        _hitSquash = new HitSquashEffect(this, SquashDuration, RecoverDuration);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_icon is not null && GetViewport().GetCamera3D() is { } camera)
            SpriteBillboard.RotateTowardCamera(_icon, camera, IconBillboardMaxDegreesPerSecond, (float)delta, IconBillboardMaxPitchDegrees);
    }

    private void SetupIcon()
    {
        if (!HasNode(IconPath) || GetNode(IconPath) is not Sprite3D icon)
            return;
        SpriteBillboard.ApplyTo(icon, PlaceholderSprite.BlobTexture, new Color(0.75f, 0.6f, 0.45f),
            billboard: BaseMaterial3D.BillboardModeEnum.Disabled);
        _icon = icon;
    }

    public void TakeDamage(double amount, string elementId)
    {
        GD.Print($"[Sandbag] {elementId} 피격 — {amount:F1} 데미지");
        DamageNumberSpawner.Spawn(this, GlobalPosition + Vector3.Up * 1.3f, amount, elementId);
        _hitSquash.Play();
    }
}
