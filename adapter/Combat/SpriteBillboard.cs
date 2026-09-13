using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// Sprite3D 하나에 카메라를 향하는 빌보드 아이콘 세팅(텍스처+색+빌보드 모드+최근접
/// 필터+무광)을 적용하는 공통 헬퍼 — placeholder 실루엣이든 실제 픽셀아트든 상관없이,
/// 화면에 붙는 2D 스프라이트라면 전부 같은 세팅을 쓴다.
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

    /// <summary>카메라를 향하는 회전을 초당 maxDegreesPerSecond로 속도 제한해 구면
    /// 보간(Slerp)으로 부드럽게 따라가게 한다. 좌우(요) 회전은 카메라 방향을 그대로
    /// 따라가지만, 상하(피치) 기울임은 maxPitchDegrees로 각도 자체를 한 번 더
    /// 클램프한다 — 카메라가 위/아래에 있을 때 스프라이트가 눕듯이 크게 기울어지면
    /// 납작한 2D 실루엣이라 훨씬 부자연스러워 보이기 때문(좌우 회전은 여전히
    /// 평면이 그대로 도는 것처럼 보여 덜 어색함). Sprite3D의 정면은 +Z, LookAt은
    /// 로컬 -Z를 target 쪽으로 향하게 하므로, 카메라의 대칭점(반대쪽)을 바라보게
    /// 해서 -Z가 카메라 반대편을, +Z가 카메라를 향하게 만든다(네이티브
    /// Billboard=Enabled 셰이더와 같은 방향 규약).</summary>
    public static void RotateTowardCamera(Node3D pivot, Camera3D camera, float maxDegreesPerSecond, float delta,
        float maxPitchDegrees = 90f)
    {
        Vector3 toCamera = camera.GlobalPosition - pivot.GlobalPosition;
        Vector3 horizontal = new(toCamera.X, 0f, toCamera.Z);
        if (horizontal.LengthSquared() < 0.0001f)
            return; // 카메라가 거의 정확히 바로 위/아래 — 수평 방향이 정의되지 않는다.

        float pitch = Mathf.Clamp(Mathf.Atan2(toCamera.Y, horizontal.Length()),
            -Mathf.DegToRad(maxPitchDegrees), Mathf.DegToRad(maxPitchDegrees));
        Vector3 clampedDirection = horizontal.Normalized() * Mathf.Cos(pitch) + Vector3.Up * Mathf.Sin(pitch);

        Quaternion current = pivot.Quaternion;
        pivot.LookAt(pivot.GlobalPosition - clampedDirection, Vector3.Up);
        Quaternion target = pivot.Quaternion;
        pivot.Quaternion = current;

        float angleDiff = current.AngleTo(target);
        if (angleDiff < 0.0001f)
            return;

        float maxStep = Mathf.DegToRad(maxDegreesPerSecond) * delta;
        float t = Mathf.Min(1f, maxStep / angleDiff);
        pivot.Quaternion = current.Slerp(target, t);
    }
}
