using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 피격 시 잠깐 찌그러졌다 튕겨 돌아오는 스쿼시 애니메이션 — Enemy와 SandbagDummy가
/// 완전히 동일한 튜닝으로 각자 구현하고 있던 것을 한 곳으로 모음. 생성 시점의
/// Scale을 기준 스케일로 기억해두고, Play()를 호출할 때마다 그 기준에서
/// 찌그러졌다 원래대로 돌아온다(연타로 다시 불려도 이전 트윈을 죽이고 새로 시작).
/// </summary>
public sealed class HitSquashEffect
{
    private readonly Node3D _target;
    private readonly Vector3 _baseScale;
    private readonly float _squashDuration;
    private readonly float _recoverDuration;
    private Tween? _tween;

    public HitSquashEffect(Node3D target, float squashDuration, float recoverDuration)
    {
        _target = target;
        _baseScale = target.Scale;
        _squashDuration = squashDuration;
        _recoverDuration = recoverDuration;
    }

    public void Play()
    {
        _tween?.Kill();
        Vector3 squashed = new(_baseScale.X * 1.25f, _baseScale.Y * 0.7f, _baseScale.Z * 1.25f);

        _tween = _target.CreateTween();
        _tween.TweenProperty(_target, "scale", squashed, _squashDuration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        _tween.TweenProperty(_target, "scale", _baseScale, _recoverDuration)
            .SetTrans(Tween.TransitionType.Elastic).SetEase(Tween.EaseType.Out);
    }
}
