using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Combat;
using Rythoom.Core.Combat;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Player;

/// <summary>
/// InputBuffer(Autoload)가 감지한 클릭/콤보 시그널을 받아 Conductor의 비트 오차로
/// 타이밍 등급을 매기고(지금은 로그만), 카메라 정면으로 원소 투사체를 발사한다.
/// 데미지 계산(DamageCalculator)은 발사 시점에 미리 해서 투사체엔 값만 실어 보낸다 —
/// 투사체 자체는 "얼마나 세게 맞았는지" 모르는 단순 운반체.
/// </summary>
public partial class PlayerCombat : Node
{
    [Export] public PackedScene? ProjectileScene;
    [Export] public float MuzzleOffset = 0.8f;

    /// <summary>클릭 판정이 나올 때마다 발신 — Reticle/RhythmRing/JudgmentPopup이 구독.</summary>
    [Signal]
    public delegate void JudgmentMadeEventHandler(string elementId, string grade);

    private Conductor _conductor = null!;
    private InputBuffer _inputBuffer = null!;
    private GameManager _gameManager = null!;
    private FpsController _controller = null!;
    private PackedScene _projectileScene = null!;

    public override void _Ready()
    {
        _conductor = GetNode<Conductor>("/root/Conductor");
        _inputBuffer = GetNode<InputBuffer>("/root/InputBuffer");
        _gameManager = GetNode<GameManager>("/root/GameManager");
        _controller = GetParent<FpsController>();
        _projectileScene = ProjectileScene ?? GD.Load<PackedScene>("res://scenes/projectile.tscn");

        _inputBuffer.ElementInput += OnElementInput;
        _inputBuffer.ComboResolved += OnComboResolved;
    }

    public override void _ExitTree()
    {
        // InputBuffer는 Autoload라 씬이 바뀌어도 안 죽는다 — 여기서 구독 해제 안 하면
        // 죽은 씬의 PlayerCombat이 계속 시그널에 매달려 있다가, 다음 클릭 때 죽은
        // 카메라를 참조하려고 해서 예외를 던지고, 그 뒤에 등록된(현재 씬의) 핸들러까지
        // 통째로 실행이 끊긴다.
        _inputBuffer.ElementInput -= OnElementInput;
        _inputBuffer.ComboResolved -= OnComboResolved;
    }

    private void OnElementInput(string elementId)
    {
        var window = BeatTimingWindow.ForSecondsPerBeat(_conductor.SecondsPerBeat);
        var grade = window.Grade(_conductor.GetOffsetFromNearestBeat());
        GD.Print($"[PlayerCombat] {elementId} 입력 — 판정: {grade}");
        EmitSignal(SignalName.JudgmentMade, elementId, grade.ToString());

        FireProjectile(elementId);
    }

    private void OnComboResolved(string skillId)
    {
        GD.Print($"[PlayerCombat] 콤보 스킬 발동: {skillId}");
    }

    private void FireProjectile(string elementId)
    {
        if (!_gameManager.TryGetElement(elementId, out ElementDefinition element))
            return;

        var camera = _controller.Camera;
        Vector3 direction = -camera.GlobalTransform.Basis.Z;
        Vector3 spawnPosition = camera.GlobalPosition + direction * MuzzleOffset;
        double damage = DamageCalculator.SingleElementDamage(element);

        var projectile = _projectileScene.Instantiate<Projectile>();
        projectile.Configure(direction, damage, elementId);
        // GlobalPosition은 트리에 들어간 뒤에 설정해야 함 — Godot 4에서 트리 밖 노드에
        // GlobalPosition을 쓰면 조용히 무시되고 (0,0,0)에 생성됨.
        GetTree().CurrentScene.AddChild(projectile);
        projectile.GlobalPosition = spawnPosition;
    }
}
