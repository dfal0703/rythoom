using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Core.Rhythm;

namespace Rythoom.Adapter.Player;

/// <summary>
/// InputBuffer(Autoload)가 감지한 클릭/콤보 시그널을 받아 Conductor의 비트 오차로
/// 타이밍 등급을 매기는 Adapter. 실제 데미지 적용 대상(적)이 아직 없어 지금은
/// GD.Print로 판정 결과만 확인 — 적 시스템이 생기면 여기서 DamageCalculator 결과를
/// 타겟에 적용하도록 확장.
/// </summary>
public partial class PlayerCombat : Node
{
    private Conductor _conductor = null!;
    private InputBuffer _inputBuffer = null!;

    public override void _Ready()
    {
        _conductor = GetNode<Conductor>("/root/Conductor");
        _inputBuffer = GetNode<InputBuffer>("/root/InputBuffer");

        _inputBuffer.ElementInput += OnElementInput;
        _inputBuffer.ComboResolved += OnComboResolved;
    }

    private void OnElementInput(string elementId)
    {
        var window = BeatTimingWindow.ForSecondsPerBeat(_conductor.SecondsPerBeat);
        var grade = window.Grade(_conductor.GetOffsetFromNearestBeat());
        GD.Print($"[PlayerCombat] {elementId} 입력 — 판정: {grade}");
    }

    private void OnComboResolved(string skillId)
    {
        GD.Print($"[PlayerCombat] 콤보 스킬 발동: {skillId}");
    }
}
