namespace Rythoom.Adapter.Combat;

/// <summary>
/// 서로 배수 관계가 아닌 세 사인파를 더한 값(대략 -1~1) — 단일 사인파는 기계적으로
/// 규칙적으로 보여서, 노이즈 텍스처 없이 불규칙한 떨림/일렁임을 흉내내는 흔한 방법.
/// AmmoHud(불꽃 실루엣)와 FpsController(카메라 셰이크)에 중복돼 있던 동일한
/// 헬퍼를 하나로 합쳤다(2026-08-18 리팩토링).
/// </summary>
public static class FlickerNoise
{
    public static float Value(double t) => (float)(
        System.Math.Sin(t * 1.0) * 0.5 +
        System.Math.Sin(t * 1.7 + 1.7) * 0.3 +
        System.Math.Sin(t * 2.9 + 0.4) * 0.2);
}
