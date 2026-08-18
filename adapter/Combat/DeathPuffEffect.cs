using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 몬스터가 쓰러질 때 그 자리에서 뭉게뭉게 부풀며 옅어지는 먼지 뭉치 이펙트
/// (2026-08-18 사용자 요청: "몬스터 사망 이펙트 다른거로 바꿔줘. 산탄총 공격
/// 이펙트랑 겹침") — 조각이 밖으로 튀어나가며 작아지는 ShardBurstEffect(산탄총
/// 피격 불똥, hit_spark_effect.tscn)와 한눈에 봐도 다르게 보이도록, 정반대의
/// 움직임(그 자리에서 서서히 커지며 옅어짐, 이동은 아주 살짝만)을 쓴다.
/// </summary>
public partial class DeathPuffEffect : Node3D
{
    [Export] public float Duration = 0.5f;
    [Export] public float DriftDistance = 0.3f;
    [Export] public float EndScale = 2.0f;

    public override void _Ready()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();

        foreach (Node child in GetChildren())
        {
            if (child is not MeshInstance3D puff || puff.MaterialOverride is not StandardMaterial3D sharedMaterial)
                continue;

            // 여러 뭉치가 재질을 그대로 공유하면 서로 알파를 덮어써버리니
            // (ShardBurstEffect와 같은 이유) 뭉치마다 복제본을 붙인다.
            var material = (StandardMaterial3D)sharedMaterial.Duplicate();
            puff.MaterialOverride = material;
            Color baseColor = material.AlbedoColor;
            Vector3 startScale = puff.Scale;

            Vector3 drift = new Vector3(
                rng.RandfRange(-1f, 1f),
                rng.RandfRange(0.2f, 1f),
                rng.RandfRange(-1f, 1f)).Normalized() * DriftDistance;

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(puff, "position", puff.Position + drift, Duration)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(puff, "scale", startScale * EndScale, Duration)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
            tween.TweenMethod(Callable.From<float>(a => SetAlpha(material, baseColor, a)), 1f, 0f, Duration)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        }

        // processAlways: false — 2026-08-18 "일시정지는 모든 시간의 흐름이 멈추어야
        // 해" 리팩토링: SceneTreeTimer 기본값(processAlways=true)은 일시정지와
        // 무관하게 흐르므로, 위 Tween(파괴 대상 노드에 바인딩되어 자동으로 일시정지와
        // 함께 멈춤)과 타이밍이 어긋나 애니메이션이 안 끝났는데 먼저 사라질 수 있었다.
        GetTree().CreateTimer(Duration, processAlways: false).Timeout += QueueFree;
    }

    private static void SetAlpha(StandardMaterial3D material, Color baseColor, float alpha)
    {
        material.AlbedoColor = baseColor with { A = baseColor.A * alpha };
    }
}
