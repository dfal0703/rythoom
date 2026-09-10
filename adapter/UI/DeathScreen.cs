using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 플레이어 체력이 0 이하가 되면 뜨는 사망 화면. PlayerHealth.Died를 구독해
/// GetTree().Paused = true로 멈추고 마우스를 보이게 한다 — PauseMenu와 같은
/// ProcessMode=Always 패턴이지만 ESC로는 안 닫힌다(사망은 되돌릴 수 없는 종료
/// 상태라 "타이틀로 이동" 버튼만이 유일한 탈출구).
///
/// 붉은 Dim을 즉시 띄우지 않고 짧게 페이드인한다(FadeInDuration, ComboFlash류와
/// 같은 알파 Tween 기법). 사망 순간 사격 중이던 클릭이 그대로 이어져 버튼을
/// 실수로 누르지 않도록, 버튼은 처음엔 숨겨뒀다가(Visible=false) Dim 페이드인 후
/// ButtonDelaySeconds만큼 더 기다린 다음 페이드인하며 나타난다.
/// </summary>
public partial class DeathScreen : Control
{
    [Export] public NodePath RootPath = "Root";
    [Export] public NodePath TitleButtonPath = "Root/Panel/TitleButton";
    [Export] public NodePath KillCountLabelPath = "Root/Panel/KillCountLabel";
    [Export] public NodePath SurvivedTimeLabelPath = "Root/Panel/SurvivedTimeLabel";
    [Export] public string TitleScenePath = "res://scenes/title.tscn";
    [Export] public float FadeInDuration = 0.6f;
    [Export] public float ButtonDelaySeconds = 1.0f;
    [Export] public float ButtonFadeInDuration = 0.4f;

    private PlayerHealth _health = null!;
    private GameManager _gameManager = null!;
    private Control _root = null!;
    private Button _titleButton = null!;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        ProcessMode = ProcessModeEnum.Always;

        _root = GetNode<Control>(RootPath);
        _root.Visible = false;

        _health = GetNode<PlayerHealth>("%Health");
        _health.Died += OnDied;
        _gameManager = GetNode<GameManager>("/root/GameManager");

        _titleButton = GetNode<Button>(TitleButtonPath);
        _titleButton.Pressed += OnTitlePressed;
    }

    public override void _ExitTree()
    {
        _health.Died -= OnDied;
    }

    private void OnDied()
    {
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;

        GetNode<Label>(KillCountLabelPath).Text = $"처치한 유닛: {_gameManager.TotalKillCount}";
        int survivedSeconds = Mathf.Max(0, Mathf.FloorToInt((float)_gameManager.BattleElapsedSeconds));
        GetNode<Label>(SurvivedTimeLabelPath).Text = $"버틴 시간: {survivedSeconds / 60:00}:{survivedSeconds % 60:00}";

        _root.Modulate = new Color(1f, 1f, 1f, 0f);
        _root.Visible = true;

        _titleButton.Visible = false;
        _titleButton.Modulate = new Color(1f, 1f, 1f, 0f);

        var tween = CreateTween();
        tween.TweenProperty(_root, "modulate:a", 1f, FadeInDuration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
        tween.TweenInterval(ButtonDelaySeconds);
        tween.TweenCallback(Callable.From(() => _titleButton.Visible = true));
        tween.TweenProperty(_titleButton, "modulate:a", 1f, ButtonFadeInDuration)
            .SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.Out);
    }

    private void OnTitlePressed()
    {
        GetTree().Paused = false;
        GetTree().ChangeSceneToFile(TitleScenePath);
    }
}
