// Swells the whole picture toward the player. The middle grows more than the edges, like a chest filling with air.
// It only ever zooms in, so nothing past the edge of the picture is shown.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;

// How far the middle of the picture is zoomed in right now. 0.05 is 5%. Driven by BeatBreathing.
uniform float swell : hint_range(0.0, 0.3) = 0.0;
// How much less the corners swell than the middle. 0 is a plain zoom, 1 keeps the corners still.
uniform float bulge : hint_range(0.0, 1.0) = 0.6;

void fragment() {
	vec2 centered = SCREEN_UV - 0.5;
	// 0 in the middle, 1 in the corners.
	float corner = dot(centered, centered) * 2.0;
	vec2 uv = 0.5 + centered * (1.0 - swell * (1.0 - bulge * corner));
	COLOR = vec4(textureLod(screen_texture, uv, 0.0).rgb, 1.0);
}
