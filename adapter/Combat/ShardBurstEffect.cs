using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 조각(Shard) 여러 개가 중심에서 사방으로 튀었다가 짧게 페이드아웃하며 사라지는
/// 범용 이펙트 — 파티클 시스템 없이 씬에 미리 배치한 MeshInstance3D 각각을
/// Tween으로 날려 보내는 방식(ExplosionEffect/ShockwaveEffect와 같은 이 프로젝트의
/// 이펙트 관례를 그대로 따름). 산탄총 피격 불똥(hit_spark_effect.tscn, 2026-08-18
/// 사용자 요청: "산탄총으로 인한 피격시 불똥이 튀는 이펙트 추가해줘")과 몬스터
/// 사망 이펙트(enemy_death_effect.tscn, 같은 요청: "몬스터 사망시의 이펙트도 하나
/// 추가해주고") 둘 다 이 스크립트 하나를 재사용하고, 조각 색/크기/개수/속도만
/// 씬마다 다르게 둔다.
/// </summary>
public partial class ShardBurstEffect : Node3D
{
    [Export] public float Duration = 0.3f;
    [Export] public float FlySpeed = 1.6f;
    [Export] public float MinSpeedScale = 0.6f;
    /// <summary>0이면 완전히 무작위 방향(아래로도 튐), 1이면 항상 위쪽 반구로만 —
    /// 바닥에 파묻히듯 아래로 튀는 조각이 어색해 보이지 않게 약간의 상향 편향을 준다.</summary>
    [Export] public float UpwardBias = 0.2f;

    public override void _Ready()
    {
        var rng = new RandomNumberGenerator();
        rng.Randomize();

        foreach (Node child in GetChildren())
        {
            if (child is not MeshInstance3D shard || shard.MaterialOverride is not StandardMaterial3D sharedMaterial)
                continue;

            // 씬에 저장된 재질을 여러 조각이 그대로 공유하면 서로 알파를 덮어써버리니
            // (BlackAltar/SpeechBubble과 같은 이유) 조각마다 복제본을 붙인다.
            var material = (StandardMaterial3D)sharedMaterial.Duplicate();
            shard.MaterialOverride = material;
            Color baseColor = material.AlbedoColor;

            Vector3 direction = new Vector3(
                rng.RandfRange(-1f, 1f),
                rng.RandfRange(UpwardBias, 1f),
                rng.RandfRange(-1f, 1f)).Normalized();
            Vector3 travel = direction * FlySpeed * rng.RandfRange(MinSpeedScale, 1f);

            var tween = CreateTween();
            tween.SetParallel(true);
            tween.TweenProperty(shard, "position", shard.Position + travel, Duration)
                .SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.Out);
            tween.TweenProperty(shard, "scale", Vector3.Zero, Duration)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
            tween.TweenMethod(Callable.From<float>(a => SetShardAlpha(material, baseColor, a)), 1f, 0f, Duration)
                .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        }

        // processAlways: false — 2026-08-18 "일시정지는 모든 시간의 흐름이 멈추어야
        // 해" 리팩토링: SceneTreeTimer 기본값(processAlways=true)은 일시정지와
        // 무관하게 흐르므로, 위 Tween(파괴 대상 노드에 바인딩되어 자동으로 일시정지와
        // 함께 멈춤)과 타이밍이 어긋나 애니메이션이 안 끝났는데 먼저 사라질 수 있었다.
        GetTree().CreateTimer(Duration, processAlways: false).Timeout += QueueFree;
    }

    private static void SetShardAlpha(StandardMaterial3D material, Color baseColor, float alpha)
    {
        material.AlbedoColor = baseColor with { A = baseColor.A * alpha };
    }
}
