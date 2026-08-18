using Godot;
using Rythoom.Adapter.Autoload;
using Rythoom.Adapter.Interaction;

namespace Rythoom.Adapter.Combat;

/// <summary>
/// 배틀맵의 검은색 제단 — 맵에서 가장 높은 지형에 소환된다(ProceduralArena.
/// SpawnBlackAltar 참고, 2026-08-18 사용자 요청: "맵에서 가장 높은 지형에 검은색
/// 제단이 소환되게 해줘"). "일반 몬스터 처치" 목표를 달성하면 우상단 목표 문구가
/// "검은색 제단에서 F키를 눌러 보스 소환"으로 바뀌는데(BattleObjectiveHud), 그
/// 문구가 가리키는 실제 상호작용 지점이 이 제단이다.
///
/// 2026-08-18 재수정("상호작용 키" 통일) — 예전엔 이 클래스가 직접 트리거 존
/// (BodyEntered/Exited)과 F 입력(_UnhandledInput)을 들었는데, 이제 IInteractable을
/// 구현하고 감지/입력은 PlayerInteraction(공용 로직, 로비 무기 제단·포탈과 공유)에
/// 맡긴다. CanInteract는 GameManager.BossAltarReady를 그대로 읽는다 — "보스 제단
/// 상호작용 목표가 생기기 전까지는 상호작용이 불가능해. 해당 목표가 생기면
/// 활성화됨 으로 바뀌어"(사용자 요청)가 정확히 이 값과 같은 타이밍이라, 화면 문구
/// 전환과 실제 상호작용 가능 여부가 항상 같이 바뀐다. StatusLabel도 같은 값을
/// "활성화됨"/"비활성화됨" 문구로 보여준다(InteractionPrompt가 세 번째 줄로 그림).
///
/// 목표가 전환되는 순간(GameManager.BossAltarObjectiveReady) 제단이 "활성화"되어
/// 빛나기 시작한다(2026-08-18 사용자 요청: "목표 전환하고 제단 활성화된 경우에는,
/// 제단에서 빛이나는 등 표시를 하자") — 받침대 재질에 보라색 발광(Emission)을 켜고,
/// GlowLight(OmniLight3D)를 보이게 해서 주변 지형도 실제로 밝힌다. 둘 다 은은하게
/// 숨쉬듯 밝기가 오르내린다(순수 사인파, AmmoHud의 깜빡임 장식과 같은 방식) —
/// 활성화 전에는 완전히 꺼진 검은 돌덩이 그대로.
///
/// 보스 몬스터가 아직 정해지지 않아서(사용자 요청으로 이번 범위 제외: "보스
/// 몬스터는 아직 정해져있지 않으니 넘어가고") 실제 소환 로직은 TODO — 지금은
/// Interact()가 로그만 남긴다.
/// </summary>
public partial class BlackAltar : Area3D, IInteractable
{
    [Export] public NodePath PedestalPath = "Pedestal";
    [Export] public NodePath GlowLightPath = "GlowLight";
    [Export] public Color ActiveGlowColor = new(0.55f, 0.25f, 0.95f, 1f);
    [Export] public float ActiveEmissionEnergyBase = 1.4f;
    [Export] public float ActiveEmissionEnergyAmplitude = 0.6f;
    [Export] public float ActiveLightEnergyBase = 1.2f;
    [Export] public float ActiveLightEnergyAmplitude = 0.5f;
    [Export] public float ActiveGlowPulseHz = 0.5f;

    private bool _active;
    private StandardMaterial3D? _pedestalMaterial;
    private OmniLight3D? _glowLight;
    private GameManager _gameManager = null!;

    public string InteractionName => "검은색 제단";
    public bool CanInteract => _gameManager.BossAltarReady;
    public string? StatusLabel => CanInteract ? "활성화됨" : "비활성화됨";

    public override void _Ready()
    {
        AddToGroup("interactable");

        // 씬에 저장된 재질을 그대로 건드리면 같은 .tscn을 또 인스턴스화할 때(여러
        // 배틀맵을 오가며 매번 새로 소환되므로) 밝기를 공유해버릴 수 있어서, 복제본을
        // 만들어 이 인스턴스 전용으로 붙인다.
        if (HasNode(PedestalPath) && GetNode(PedestalPath) is MeshInstance3D pedestal &&
            pedestal.MaterialOverride is StandardMaterial3D sharedMaterial)
        {
            _pedestalMaterial = (StandardMaterial3D)sharedMaterial.Duplicate();
            pedestal.MaterialOverride = _pedestalMaterial;
        }

        if (HasNode(GlowLightPath) && GetNode(GlowLightPath) is OmniLight3D light)
            _glowLight = light;

        _gameManager = GetNode<GameManager>("/root/GameManager");
        _gameManager.BossAltarObjectiveReady += OnBossAltarReady;
    }

    public override void _ExitTree()
    {
        _gameManager.BossAltarObjectiveReady -= OnBossAltarReady;
    }

    private void OnBossAltarReady()
    {
        _active = true;

        if (_pedestalMaterial is not null)
        {
            _pedestalMaterial.EmissionEnabled = true;
            _pedestalMaterial.Emission = ActiveGlowColor;
        }

        if (_glowLight is not null)
        {
            _glowLight.LightColor = ActiveGlowColor;
            _glowLight.Visible = true;
        }
    }

    public override void _Process(double delta)
    {
        if (!_active)
            return;

        double now = Time.GetTicksMsec() / 1000.0;
        float pulse = (float)(Mathf.Sin(now * Mathf.Tau * ActiveGlowPulseHz) * 0.5 + 0.5);

        if (_pedestalMaterial is not null)
            _pedestalMaterial.EmissionEnergyMultiplier = ActiveEmissionEnergyBase + pulse * ActiveEmissionEnergyAmplitude;

        if (_glowLight is not null)
            _glowLight.LightEnergy = ActiveLightEnergyBase + pulse * ActiveLightEnergyAmplitude;
    }

    public void Interact()
    {
        // TODO: 보스 몬스터가 정해지면 여기서 실제로 스폰.
        GD.Print("[BlackAltar] 보스 소환! (보스 몬스터 미정 — TODO)");
    }
}
