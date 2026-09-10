namespace Rythoom.Adapter.Combat;

/// <summary>
/// 서로 배수 관계가 아닌 세 사인파를 더한 값(대략 -1~1) — 단일 사인파는 기계적으로
/// 규칙적으로 보여서, 노이즈 텍스처 없이 불규칙한 떨림/일렁임을 흉내내는 흔한 방법.
/// AmmoHud(불꽃 실루엣), FpsController(카메라 셰이크) 등 여러 곳에서 공용으로 쓴다.
/// </summary>
public static class FlickerNoise
{
    public static float Value(double t) => (float)(
        System.Math.Sin(t * 1.0) * 0.5 +
        System.Math.Sin(t * 1.7 + 1.7) * 0.3 +
        System.Math.Sin(t * 2.9 + 0.4) * 0.2);
}
