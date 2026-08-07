using Godot;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 화면 중앙 십자 조준선. 평소엔 흰색이고, PlayerCombat.JudgmentMade가 오면
/// 판정 등급 색으로 잠깐 번쩍였다가 흰색으로 되돌아온다. 씬 안(player.tscn)의
/// %Combat 유니크 노드를 직접 구독하므로 Autoload를 거칠 필요가 없다.
/// </summary>
public partial class Reticle : Control
{
    [Export] public float ArmLength = 10f;
    [Export] public float Thickness = 2f;
    [Export] public float Gap = 4f;
    [Export] public float FlashDuration = 0.25f;

    private PlayerCombat _combat = null!;
    private Color _color = Colors.White;
    private Tween? _flashTween;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _combat = GetNode<PlayerCombat>("%Combat");
        _combat.JudgmentMade += OnJudgmentMade;
    }

    public override void _ExitTree()
    {
        _combat.JudgmentMade -= OnJudgmentMade;
    }

    private void OnJudgmentMade(string elementId, string grade)
    {
        _flashTween?.Kill();
        SetColor(JudgmentColor.For(grade));

        _flashTween = CreateTween();
        _flashTween.TweenMethod(Callable.From<Color>(SetColor), _color, Colors.White, FlashDuration);
    }

    private void SetColor(Color color)
    {
        _color = color;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 center = Size / 2f;
        DrawLine(center - new Vector2(0, Gap + ArmLength), center - new Vector2(0, Gap), _color, Thickness);
        DrawLine(center + new Vector2(0, Gap), center + new Vector2(0, Gap + ArmLength), _color, Thickness);
        DrawLine(center - new Vector2(Gap + ArmLength, 0), center - new Vector2(Gap, 0), _color, Thickness);
        DrawLine(center + new Vector2(Gap, 0), center + new Vector2(Gap + ArmLength, 0), _color, Thickness);
    }
}
