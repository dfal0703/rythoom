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

    /// <summary>카메라를 향하는 회전(쿼터니언 전체, 상하좌우 모두)을 초당
    /// maxDegreesPerSecond로 속도 제한해 구면 보간(Slerp)으로 부드럽게 따라가게 한다.
    /// 목표 각도는 Node3D.LookAt으로 구하되, LookAt은 로컬 -Z를 target 쪽으로 향하게
    /// 하고 Sprite3D의 정면은 +Z라서, 카메라의 대칭점(반대쪽)을 바라보게 해서 -Z가
    /// 카메라 반대편을, +Z가 카메라를 향하게 만든다(네이티브 Billboard=Enabled 셰이더와
    /// 동일한 결과).</summary>
    public static void RotateTowardCamera(Node3D pivot, Camera3D camera, float maxDegreesPerSecond, float delta)
    {
        Vector3 toCamera = camera.GlobalPosition - pivot.GlobalPosition;
        if (toCamera.LengthSquared() < 0.0001f)
            return; // 카메라와 거의 같은 위치 — 방향이 정의되지 않으니 이번 프레임은 건너뛴다.
        if (Mathf.Abs(toCamera.Normalized().Dot(Vector3.Up)) > 0.9999f)
            return; // 카메라가 거의 정확히 바로 위/아래 — LookAt이 Up 벡터와 평행해져 정의되지 않는다.

        Quaternion current = pivot.Quaternion;
        Vector3 awayFromCamera = pivot.GlobalPosition - toCamera;
        pivot.LookAt(awayFromCamera, Vector3.Up);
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
