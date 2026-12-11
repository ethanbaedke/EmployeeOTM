// Full-screen overlay that redraws everything beneath it as if shown on a curved CRT filling the window.
// The picture bulges outward and is zoomed so it always covers the whole window, trimming a little off its edges.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;

group_uniforms Screen;
uniform float curvature : hint_range(0.0, 0.5) = 0.07;
group_uniforms;

group_uniforms CRT;
uniform float scanline_count : hint_range(100.0, 1080.0) = 300.0;
uniform float scanline_strength : hint_range(0.0, 1.0) = 0.35;
// Strength of the RGB aperture grille pattern.
uniform float mask_strength : hint_range(0.0, 1.0) = 0.2;
// Colour fringing at the screen edges, in pixels.
uniform float chromatic_aberration : hint_range(0.0, 8.0) = 2.0;
uniform float bloom_strength : hint_range(0.0, 1.0) = 0.25;
uniform float bloom_radius : hint_range(0.0, 12.0) = 5.0;
uniform float vignette_strength : hint_range(0.0, 1.0) = 0.3;
uniform float flicker_strength : hint_range(0.0, 0.1) = 0.01;
uniform float noise_strength : hint_range(0.0, 0.2) = 0.03;
uniform float rolling_bar_strength : hint_range(0.0, 0.2) = 0.03;
uniform float brightness : hint_range(0.5, 2.0) = 1.15;
// Unlit phosphor colour: CRT blacks are never fully black.
uniform vec3 black_level : source_color = vec3(0.02, 0.025, 0.025);
group_uniforms;

float hash(vec2 p) {
	return fract(sin(dot(p, vec2(12.9898, 78.233))) * 43758.5453);
}

vec3 sample_game(vec2 uv) {
	return texture(screen_texture, clamp(uv, vec2(0.0), vec2(1.0))).rgb;
}

vec3 crt_color(vec2 game_uv, vec2 centered, vec2 pixel_size, vec2 frag_coord) {
	// Chromatic aberration grows toward the edges.
	vec2 ca_offset = centered * dot(centered, centered) * chromatic_aberration * pixel_size;
	vec3 col;
	col.r = sample_game(game_uv + ca_offset).r;
	col.g = sample_game(game_uv).g;
	col.b = sample_game(game_uv - ca_offset).b;

	// Cheap bloom: a ring of taps around the pixel, squared so only bright areas glow.
	vec3 glow = vec3(0.0);
	for (int i = 0; i < 8; i++) {
		float a = float(i) * TAU / 8.0;
		glow += sample_game(game_uv + vec2(cos(a), sin(a)) * bloom_radius * pixel_size);
	}
	glow /= 8.0;
	col += glow * glow * bloom_strength;

	// Scanlines: bright pixels bleed into the dark gap, like a real beam.
	float line = 0.5 + 0.5 * cos(game_uv.y * scanline_count * TAU);
	float luma = dot(col, vec3(0.299, 0.587, 0.114));
	float scan = mix(1.0 - scanline_strength, 1.0, pow(line, mix(1.5, 0.5, clamp(luma, 0.0, 1.0))));
	col *= scan;

	// Aperture grille: vertical RGB stripes in output pixels.
	int stripe = int(mod(frag_coord.x, 3.0));
	vec3 mask = vec3(stripe == 0 ? 1.0 : 0.0, stripe == 1 ? 1.0 : 0.0, stripe == 2 ? 1.0 : 0.0);
	col *= mix(vec3(1.0), mask * 1.5 + 0.25, mask_strength);

	// Rolling bar, flicker and noise.
	float bar_pos = fract(game_uv.y - TIME * 0.08);
	float bar = smoothstep(0.0, 0.1, bar_pos) * smoothstep(0.2, 0.1, bar_pos);
	col += rolling_bar_strength * bar;
	col *= 1.0 + flicker_strength * sin(TIME * 120.0);
	col += (hash(frag_coord + fract(TIME) * 100.0) - 0.5) * noise_strength;

	col *= brightness;

	// Vignette.
	vec2 v = game_uv * (1.0 - game_uv);
	float vig = clamp(pow(v.x * v.y * 16.0, vignette_strength), 0.0, 1.0);
	col *= vig;

	return black_level + col * (1.0 - black_level);
}

void fragment() {
	// Bulge the picture outward from the centre of the window, zoomed in just enough that the window's corners land
	// on the picture's corners, so the picture always covers the whole window.
	vec2 s = SCREEN_UV * 2.0 - 1.0;
	vec2 centered = s * (1.0 + curvature * s.yx * s.yx) / (1.0 + curvature);
	vec2 game_uv = centered * 0.5 + 0.5;

	COLOR = vec4(crt_color(game_uv, centered, SCREEN_PIXEL_SIZE, FRAGCOORD.xy), 1.0);
}
