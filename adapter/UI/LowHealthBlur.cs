using Godot;
using Rythoom.Adapter.Player;
using Rythoom.Core.Combat;

namespace Rythoom.Adapter.UI;

/// <summary>
/// 체력이 적어질수록 3D 시야가 흐려진다. 체력 비율에서 LowHealthVision.Intensity가 흐림 세기(0~1)를 정하면, 화면을
/// 덮는 셰이더가 화면 텍스처를 밉맵 레벨을 올려가며 뭉개고(가장자리일수록 더 흐리게) 붉은 테두리를 덧씌운다. 세기는
/// 한 번에 확 바뀌지 않고 SmoothSpeed로 서서히 따라간다. 체력이 아주 낮으면 흐림이 심장 박동처럼 살짝 맥동한다.
///
/// HUD(체력 바·악보 등)는 흐려지지 않게 CombatHud 맨 앞 자식으로 둔다 — 화면 텍스처는 그 노드가 그려지는 시점까지의
/// 화면이라, 이 노드보다 뒤에 그려지는 HUD는 선명하다. 흐려질 게 없으면(세기 0) 숨겨서 아무 비용도 안 든다.
/// </summary>
public partial class LowHealthBlur : Control
{
    private const string ShaderCode = @"
shader_type canvas_item;
uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;
uniform float intensity : hint_range(0.0, 1.0) = 0.0;
uniform float max_lod = 3.5;
uniform vec4 vignette_color : source_color = vec4(0.55, 0.02, 0.02, 1.0);

void fragment() {
    vec2 uv = SCREEN_UV;
    float d = distance(uv, vec2(0.5)) * 1.4142;
    float edge = smoothstep(0.15, 1.0, d);
    float lod = intensity * max_lod * mix(0.35, 1.0, edge);
    vec3 col = textureLod(screen_texture, uv, lod).rgb;
    col = mix(col, col * vec3(1.0, 0.6, 0.6), intensity * 0.5);
    col = mix(col, vignette_color.rgb, intensity * 0.55 * edge * edge);
    COLOR = vec4(col, 1.0);
}";

    /// <summary>흐림 세기가 목표를 따라가는 속도(초당 0~1 단위).</summary>
    [Export] public float SmoothSpeed = 1.5f;

    /// <summary>체력 비율이 이 값 아래면 흐림이 박동하듯 맥동한다.</summary>
    [Export] public float PulseBelowRatio = 0.25f;

    /// <summary>화면이 거의 선명하다고 보고 숨기는 세기.</summary>
    private const float HiddenBelow = 0.005f;

    private PlayerHealth _health = null!;
    private ShaderMaterial _material = null!;
    private ColorRect _overlay = null!;
    private float _intensity;
    private float _pulseTime;

    /// <summary>지금 화면에 적용 중인 흐림 세기(0~1, 맥동 반영 전).</summary>
    public float CurrentIntensity => _intensity;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _health = GetNode<PlayerHealth>("%Health");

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
        double ratio = _health.MaxHealth > 0.0 ? _health.CurrentHealth / _health.MaxHealth : 1.0;
        float target = (float)LowHealthVision.Intensity(ratio);
        _intensity = Mathf.MoveToward(_intensity, target, SmoothSpeed * (float)delta);

        _overlay.Visible = _intensity > HiddenBelow;
        if (!_overlay.Visible)
            return;

        _pulseTime += (float)delta;
        float pulse = ratio < PulseBelowRatio ? 0.92f + 0.08f * Mathf.Sin(_pulseTime * 6f) : 1f;
        _material.SetShaderParameter("intensity", _intensity * pulse);
    }
}
