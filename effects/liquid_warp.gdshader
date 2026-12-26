// Bends the picture as if it were seen through moving liquid. Two things add up:
// - Ripples: slow waves that are always rolling through the whole picture.
// - Shockwaves: rings that spread out from a collision, pushing the picture outward and catching the light as they pass.
// LiquidWarp drives everything in the Driven group. Distances are in screen heights.
shader_type canvas_item;
render_mode unshaded;

const int MAX_SHOCKWAVES = 8;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;

// How many ripples fit across the height of the screen. Lower is broader and lazier.
uniform float ripple_count : hint_range(0.5, 10.0) = 2.5;
// Thickness of a shockwave's ring.
uniform float shockwave_width : hint_range(0.01, 0.5) = 0.09;
// How much a shockwave lightens and darkens what it passes over. This is what makes it visible on the plain wall.
uniform float shockwave_shine : hint_range(0.0, 1.0) = 0.04;

group_uniforms Driven;
uniform float ripple_size = 0.0;
uniform float ripple_phase = 0.0;
// Per shockwave: where it started (xy), how far it has spread (z) and how far it pushes the picture (w).
uniform vec4 shockwaves[MAX_SHOCKWAVES];
uniform int shockwave_count = 0;
// The push that gets the full shine.
uniform float full_shockwave_size = 0.0056;

void fragment() {
	float aspect = SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x;
	vec2 p = SCREEN_UV * vec2(aspect, 1.0);

	// Waves of different lengths and speeds, so the pattern never visibly repeats.
	float f = ripple_count * TAU;
	vec2 push = vec2(
		sin(p.y * f + ripple_phase * 1.3) * 0.65 + sin((p.y * 0.6 + p.x * 0.5) * f - ripple_phase * 0.9) * 0.35,
		sin(p.x * f * 0.8 - ripple_phase * 1.1) * 0.65 + sin((p.x * 0.5 - p.y * 0.7) * f + ripple_phase * 0.7) * 0.35);
	push *= ripple_size;

	float shine = 0.0;
	for (int i = 0; i < shockwave_count; i++) {
		vec2 from_centre = p - shockwaves[i].xy;
		float dist = length(from_centre);
		float x = (dist - shockwaves[i].z) / shockwave_width;
		// Rises to 1 just outside the ring and falls to -1 just inside it.
		float ring = 2.33 * x * exp(-x * x);
		push -= from_centre / max(dist, 0.001) * ring * shockwaves[i].w;
		shine += ring * shockwaves[i].w / full_shockwave_size;
	}

	// Hold the edges of the picture still, so that nothing past them is pulled into view.
	vec2 to_edge = min(SCREEN_UV, 1.0 - SCREEN_UV) * vec2(aspect, 1.0);
	push *= smoothstep(0.0, 0.07, min(to_edge.x, to_edge.y));

	vec2 uv = clamp(SCREEN_UV + push / vec2(aspect, 1.0), vec2(0.0), vec2(1.0));
	vec3 col = textureLod(screen_texture, uv, 0.0).rgb;
	COLOR = vec4(col * (1.0 + clamp(shine, -1.0, 1.0) * shockwave_shine), 1.0);
}
