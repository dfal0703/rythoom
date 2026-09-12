shader_type spatial;

// 총열 메시 로컬 Y좌표(=총구~약실 축)를 따라 검정 gunmetal에서 벌건 색으로
// 번지는 그라데이션. 총구 쪽(로컬 +Y)이 항상 약실 쪽(로컬 -Y)보다 더 뜨겁게
// 보이도록 muzzle_bias로 최소치를 갈라둔다 — heat_ratio가 1이어도 약실 쪽은
// muzzle_bias까지만 달아오르고, 총구 쪽만 완전히 벌겋게 된다.
uniform vec4 albedo_cold : source_color = vec4(0.07, 0.07, 0.08, 1.0);
uniform vec4 albedo_hot : source_color = vec4(0.95, 0.15, 0.03, 1.0);
uniform float heat_ratio : hint_range(0.0, 1.0) = 0.0;
uniform float half_height = 0.275;
uniform float muzzle_bias : hint_range(0.0, 1.0) = 0.05;
// t(0=약실~1=총구)를 거듭제곱으로 눌러서 총구 근처에서만 확 빨개지도록 하되,
// smoothstep+평평한 구간 조합은 경계선이 뚜렷하게 보여서 대신 연속적인 pow
// 곡선 하나로 — 평평한 구간이 없어 어디서도 색이 뚝 끊기지 않고 총구 쪽으로
// 갈수록 계속 진해지기만 한다.
uniform float gradient_power : hint_range(0.5, 4.0) = 2.4;
uniform float metallic_value : hint_range(0.0, 1.0) = 0.75;
uniform float roughness_value : hint_range(0.0, 1.0) = 0.3;
uniform float emission_max = 2.5;

varying float v_gradient;

void vertex() {
	float t = clamp((VERTEX.y / half_height + 1.0) * 0.5, 0.0, 1.0);
	v_gradient = mix(muzzle_bias, 1.0, pow(t, gradient_power));
}

void fragment() {
	float g = v_gradient * heat_ratio;
	vec4 col = mix(albedo_cold, albedo_hot, g);
	ALBEDO = col.rgb;
	METALLIC = metallic_value;
	ROUGHNESS = roughness_value;
	EMISSION = albedo_hot.rgb * g * emission_max;
}
