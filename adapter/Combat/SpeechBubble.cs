using Godot;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 머리 위에 뜨는 대사/반응 말풍선. 위로 살짝 떠오르며 페이드아웃하다 스스로
/// 사라지고(DamageNumber와 같은 구조), 뒤에 반투명 배경판(Background)이 있어서
/// "말풍선"처럼 보인다(2026-08-18 사용자 요청: "상호작용 시, 머리 위에 말풍선이
/// 하나 생기고 대사를 내뱉어"). GuideMonster가 대화(Interact)뿐 아니라 피격
/// 반응(TakeDamage)에도 이 하나로 통일해서 쓴다(재수정: "상호작용 대사처럼 뜨게
/// 해줘" — 처음엔 배경 없는 FloatingText로 따로 뒀다가 폐기하고 합침).
/// </summary>
public partial class SpeechBubble : Node3D
{
    [Export] public NodePath LabelPath = "Label3D";
    [Export] public NodePath BackgroundPath = "Background";
    [Export] public float RiseDistance = 0.3f;
    [Export] public float Duration = 3.2f;

    private StandardMaterial3D _backgroundMaterial = null!;
    private Color _backgroundBaseColor;

    public void Configure(string text)
    {
        GetNode<Label3D>(LabelPath).Text = text;
    }

    public override void _Ready()
    {
        var label = GetNode<Label3D>(LabelPath);
        var background = GetNode<MeshInstance3D>(BackgroundPath);

        // 여러 말풍선이 동시에 떠도 서로 알파를 공유하지 않도록 재질을 복제한다
        // (BlackAltar.OnBossAltarReady와 같은 이유 — 씬에 저장된 재질을 그대로
        // 건드리면 인스턴스끼리 공유됨).
        _backgroundMaterial = (StandardMaterial3D)((StandardMaterial3D)background.MaterialOverride!).Duplicate();
        background.MaterialOverride = _backgroundMaterial;
        _backgroundBaseColor = _backgroundMaterial.AlbedoColor;

        var tween = CreateTween();
        tween.SetParallel(true);
        tween.TweenProperty(this, "position:y", RiseDistance, Duration)
            .AsRelative()
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);

        float fadeStart = Duration * 0.7f;
        float fadeDuration = Duration - fadeStart;
        tween.TweenProperty(label, "modulate:a", 0f, fadeDuration).SetDelay(fadeStart)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.In);
        tween.TweenMethod(Callable.From<float>(SetBackgroundAlpha), 1f, 0f, fadeDuration).SetDelay(fadeStart);
        tween.TweenCallback(Callable.From(QueueFree)).SetDelay(Duration);
    }

    private void SetBackgroundAlpha(float alphaScale)
    {
        _backgroundMaterial.AlbedoColor = _backgroundBaseColor with { A = _backgroundBaseColor.A * alphaScale };
    }
}
