using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 플레이어 체력이 0 이하가 되면 뜨는 사망 화면(2026-08-18 사용자 요청: "체력
/// 0이하 되었을때 게임 정지 후 사망 연출 추가해주고, '타이틀로 이동' 버튼 눌러서
/// 타이틀로 가게 해줘").
///
/// PlayerHealth.Died를 구독해서 뜨는 순간 GetTree().Paused = true로 게임을
/// 멈추고, 마우스를 보이게 해서 버튼을 누를 수 있게 한다 — PauseMenu와 같은 패턴
/// (ProcessMode = Always라 일시정지 중에도 이 화면 자체와 버튼은 계속 입력을
/// 받는다)이지만, ESC로는 안 닫힌다 — 사망은 되돌릴 수 있는 일시정지가 아니라
/// 종료 상태라, 유일한 탈출구는 "타이틀로 이동" 버튼뿐이다.
///
/// "사망 연출"은 화면을 붉게 물들이는 Dim이 순간적으로 팍 뜨는 대신 짧게
/// 페이드인되는 것으로 표현한다(FadeInDuration) — ComboFlash류의 알파 Tween과
/// 같은 기법.
///
/// 2026-08-18 사용자 요청: "탄 발사하다가 사망후 바로 타이틀 돌아가기 버튼
/// 눌러버릴 수 있으니. 잠시 스스륵하면서 사망하는 연출 후에 버튼 띄워줘. 버튼
/// 나오는데에도 시간간격 조금 두고" — 사망 순간 마우스가 사격 중이던 위치 그대로
/// 클릭이 이어질 수 있어, 그 클릭이 실수로 버튼을 눌러버리지 않도록 버튼을 처음엔
/// 숨겨뒀다가(Visible=false라 그동안은 클릭 자체가 안 먹힘) Dim 페이드인이 끝난
/// 뒤에도 ButtonDelaySeconds만큼 더 기다린 다음에야 페이드인하며 나타난다.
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
