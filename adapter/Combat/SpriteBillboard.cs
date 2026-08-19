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

    /// <summary>네이티브 Enabled 빌보드는 카메라가 움직이면 매 프레임 셰이더에서 즉시
    /// 정확한 각도로(상하좌우 전부) 맞춰버려서, 카메라가 유닛 옆을 스치듯 가까이
    /// 지나가면 스프라이트가 그만큼 뚝뚝 끊기듯 홱 돈다(2026-08-18 사용자 요청: "빌보드
    /// 형식의 오브젝트들 y축 피벗 전환에 제한 수치 두기. 더 자연스럽게 되기 용도" —
    /// 유닛들(Enemy) 얘기, 회전 속도 제한 방식으로 확인받음).
    ///
    /// 재수정(2026-08-18, "몬스터가 아래에서 위를 보는거 같거나 마치 누워있는것
    /// 같은 부자연스러운 상황이 생겨"): 처음엔 Y축(좌우)만 직접 돌리고 상하 기울임은
    /// 아예 안 건드리는 방식으로 짰는데, 그러면 원래 Enabled 빌보드가 매 프레임 해주던
    /// "카메라 높이에 맞춰 상하로도 기울여서 항상 정면으로 보이게" 하는 보정이
    /// 통째로 없어져서, 플레이어와 몬스터 높이가 다를 때(특히 가까이서 스칠 때 각도
    /// 변화가 큼) 스프라이트가 위/아래로 심하게 찌그러져 누워있는 것처럼 보였다 —
    /// 즉 반대로 더 나빠짐. 그래서 상하좌우 전체를 다시 카메라 쪽으로 향하게 하되,
    /// 그 회전 자체(쿼터니언 전체)를 초당 maxDegreesPerSecond까지만 구면 보간(Slerp)
    /// 으로 따라가게 바꿨다 — 목표 각도는 Node3D.LookAt(엔진이 이미 검증된 방식)으로
    /// 구한다. 단, LookAt은 항상 로컬 -Z를 target 쪽으로 향하게 하는데 Sprite3D의
    /// 정면은 +Z(Godot 컨벤션)라서, 카메라 위치를 그대로 넘기면 스프라이트 뒷면이
    /// 카메라를 향하게 된다 — 그래서 카메라의 대칭점(반대쪽)을 바라보게 해서 -Z가
    /// 카메라 반대편을, +Z(정면)가 카메라를 향하게 만든다. 네이티브 Billboard=Enabled
    /// 셰이더(material.cpp, INV_VIEW_MATRIX 기반 카메라 basis 복사)도 결국 +Z가
    /// 카메라 쪽을 향하도록 구성되므로 동일한 결과.</summary>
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
