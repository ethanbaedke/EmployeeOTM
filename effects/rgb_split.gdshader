// Full-screen effect that splits the red, green and blue channels apart and drifts each one around on smooth noise.
// The three offsets are balanced around zero, so the picture stays put while its colours separate.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear, repeat_disable;

// Overall amount, driven by OtmScreenEffects. 1 moves each channel up to max_offset pixels.
uniform float strength : hint_range(0.0, 4.0) = 0.6;
uniform float max_offset : hint_range(0.0, 64.0) = 20.0;
// How quickly the channels wander. Lower is slower.
uniform float drift_speed : hint_range(0.0, 2.0) = 0.25;

float hash(float n) {
	return fract(sin(n * 127.1) * 43758.5453);
}

// Smooth 1D value noise in the range -1..1.
float noise(float x) {
	float i = floor(x);
	float f = fract(x);
	float u = f * f * (3.0 - 2.0 * f);
	return mix(hash(i), hash(i + 1.0), u) * 2.0 - 1.0;
}

// Two octaves of noise, so the drift has slow sweeps with a little wobble on top.
float drift(float t, float seed) {
	return noise(t + seed * 17.0) * 0.75 + noise(t * 2.3 + seed * 31.0) * 0.25;
}

vec2 channel_offset(float t, float seed) {
	return vec2(drift(t, seed), drift(t, seed + 0.5));
}

void fragment() {
	float t = TIME * drift_speed;
	vec2 r = channel_offset(t, 1.0);
	vec2 g = channel_offset(t, 2.0);
	vec2 b = channel_offset(t, 3.0);

	// Keep the average offset at zero so the image as a whole doesn't drift.
	vec2 mean = (r + g + b) / 3.0;
	vec2 scale = max_offset * strength * SCREEN_PIXEL_SIZE;
	r = (r - mean) * scale;
	g = (g - mean) * scale;
	b = (b - mean) * scale;

	vec3 col;
	col.r = texture(screen_texture, clamp(SCREEN_UV + r, 0.0, 1.0)).r;
	col.g = texture(screen_texture, clamp(SCREEN_UV + g, 0.0, 1.0)).g;
	col.b = texture(screen_texture, clamp(SCREEN_UV + b, 0.0, 1.0)).b;
	COLOR = vec4(col, 1.0);
}
