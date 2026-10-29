using Godot;
using Rythoom.Adapter.Player;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 이동 속도가 잠깐 오르는 동안(아이템 "질주"로 맞은 직후, "재장전 질주"로 재장전하는 중 — FpsController.
/// TemporarySpeedBoostEnvelope) 화면 가장자리에서 바람 줄기가 중심 바깥으로 쭉쭉 스쳐 지나가게 한다. 화면 전체를 덮는
/// 셰이더가 방사형으로 줄기를 그리고(줄기마다 속도·길이·굵기가 달라 바람이 흩날리는 느낌), 조준선이 있는 중앙은
/// 비워 둔다. 세기는 빨리 켜지고 서서히 꺼진다. 시간은 이 노드의 _Process delta 누적이라 일시정지 중에는 줄기도
/// 같이 멈춘다. 효과가 없을 때는 숨겨서 아무 비용도 안 든다.
///
/// HUD(체력 바·악보 등)가 줄기에 가려지지 않게 CombatHud의 앞쪽 자식으로 둔다.
/// </summary>
public partial class SpeedWindEffect : Control
{
    private const string ShaderCode = @"
shader_type canvas_item;
uniform float intensity : hint_range(0.0, 1.0) = 0.0;
uniform float t = 0.0;
uniform float slices = 72.0;
uniform vec4 streak_color : source_color = vec4(0.88, 0.95, 1.0, 1.0);

float hash(float n) { return fract(sin(n * 78.233) * 43758.5453); }

void fragment() {
    float aspect = SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
    vec2 p = (UV - 0.5) * vec2(aspect, 1.0);
    float r = length(p);
    float s = (atan(p.y, p.x) / 6.2831853 + 0.5) * slices;
    float id = floor(s);
    float cell = fract(s) - 0.5;

    float rnd = hash(id);
    float rnd2 = hash(id + 17.0);
    float rnd3 = hash(id + 41.0);

    float phase = fract(t * (0.9 + rnd * 1.3) + rnd2);
    float head = mix(0.2, 1.35, phase);
    float len = 0.22 + rnd3 * 0.4;
    float along = smoothstep(head - len, head, r) * (1.0 - smoothstep(head, head + 0.05, r));

    float width = 0.05 + rnd * 0.1;
    float across = 1.0 - smoothstep(width * 0.35, width, abs(cell));

    float present = step(0.4, hash(id + 5.0));
    float outer = smoothstep(0.3, 0.72, r);
    float streak = along * across * present * outer * 0.75;
    float rush = smoothstep(0.55, 1.05, r) * 0.1;

    COLOR = vec4(streak_color.rgb, clamp(streak + rush, 0.0, 1.0) * intensity);
}";

    /// <summary>세기가 올라가는 속도(초당 0~1 단위) — 켜질 때는 빠르게.</summary>
    [Export] public float FadeInSpeed = 7f;

    /// <summary>세기가 내려가는 속도(초당 0~1 단위) — 꺼질 때는 서서히.</summary>
    [Export] public float FadeOutSpeed = 2.5f;

    /// <summary>화면에 아무것도 안 보인다고 보고 숨기는 세기.</summary>
    private const float HiddenBelow = 0.005f;

    private FpsController _controller = null!;
    private ShaderMaterial _material = null!;
    private ColorRect _overlay = null!;
    private float _intensity;
    private float _time;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _controller = GetOwner<FpsController>();

        _material = new ShaderMaterial { Shader = new Shader { Code = ShaderCode } };
        _overlay = new ColorRect
        {
            MouseFilter = MouseFilterEnum.Ignore,
            Material = _material,
            Visible = false,
        };
        _overlay.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(_overlay);
    }

    public override void _Process(double delta)
    {
        float target = _controller.TemporarySpeedBoostEnvelope;
        float speed = target > _intensity ? FadeInSpeed : FadeOutSpeed;
        _intensity = Mathf.MoveToward(_intensity, target, speed * (float)delta);

        _overlay.Visible = _intensity > HiddenBelow;
        if (!_overlay.Visible)
            return;

        _time += (float)delta;
        _material.SetShaderParameter("intensity", _intensity);
        _material.SetShaderParameter("t", _time);
    }
}
