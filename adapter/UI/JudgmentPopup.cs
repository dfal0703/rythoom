using Godot;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 조준선 위에 "PERFECT/GOOD/MISS"를 짧게 띄우는 텍스트 팝업. 뜨면서 위로 살짝 이동하고
/// 페이드아웃한다. 위치는 씬(player.tscn)에서 anchor로 고정해두고, 애니메이션 시작점으로만 사용.
/// </summary>
public partial class JudgmentPopup : Label
{
    [Export] public float RiseDistance = 24f;
    [Export] public float Duration = 0.5f;

    private PlayerCombat _combat = null!;
    private Vector2 _basePosition;
    private Tween? _tween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Modulate = new Color(1f, 1f, 1f, 0f);
        _basePosition = Position;

        _combat = GetNode<PlayerCombat>("%Combat");
        _combat.JudgmentMade += OnJudgmentMade;
    }

    public override void _ExitTree()
    {
        _combat.JudgmentMade -= OnJudgmentMade;
    }

    private void OnJudgmentMade(string elementId, string grade)
    {
        Text = grade.ToUpperInvariant();
        Modulate = JudgmentColor.For(grade);
        Position = _basePosition;

        _tween?.Kill();
        _tween = CreateTween();
        _tween.SetParallel();
        _tween.TweenProperty(this, "position", _basePosition - new Vector2(0, RiseDistance), Duration);
        _tween.TweenProperty(this, "modulate:a", 0f, Duration);
    }
}
