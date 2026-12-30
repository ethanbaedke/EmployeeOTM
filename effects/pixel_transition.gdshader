shader_type canvas_item;

// Covers the screen in black pixels and clears them again, like an old computer redrawing it. A diagonal wave sweeps
// from the top left to the bottom right, and each pixel fades to black as it passes, so the edge is a gradient made of
// pixels. A second wave going the same way clears them. It only draws over the screen, and never reads or changes it.

// 0 is clear, 1 is fully black, and 2 is clear again.
uniform float progress : hint_range(0.0, 2.0) = 0.0;
// The size of the screen in pixels, whatever size it's drawn at.
uniform vec2 resolution = vec2(1920.0, 1080.0);
// The size of each black pixel. Should divide evenly into the resolution.
uniform float pixel_size = 24.0;
// How much of the way across the screen the wave takes up. Smaller is a sharper edge.
uniform float wave_width : hint_range(0.05, 1.0) = 0.3;
// How unevenly neighbouring pixels fade. 0 is a clean gradient, and higher values scatter the edge.
uniform float scatter : hint_range(0.0, 1.0) = 0.15;

// The order the pixels in each 8x8 group start fading in, from 0 to 63.
float dither(ivec2 cell) {
	int x = cell.x ^ cell.y;
	int y = cell.y;
	int order = 0;
	for (int bit = 0; bit < 3; bit++) {
		order = (order << 2) | (((x >> bit) & 1) << 1) | ((y >> bit) & 1);
	}
	return float(order);
}

void fragment() {
	vec2 cell = floor(UV * resolution / pixel_size);
	// 0 in the top left corner and 1 in the bottom right.
	float distance_across = dot((cell + 0.5) * pixel_size / resolution, vec2(0.5));

	// How far through the wave this pixel is: 0 before it arrives, and 1 once it has passed.
	bool revealing = progress > 1.0;
	float wave_progress = revealing ? progress - 1.0 : progress;
	float passed = clamp((wave_progress * (1.0 + wave_width) - distance_across) / wave_width, 0.0, 1.0);
	float covered = revealing ? 1.0 - passed : passed;

	// Pixels later in the pattern wait a little longer, but all of them are done by the end.
	float delay = dither(ivec2(cell) % 8) / 63.0 * scatter;
	float fade = clamp(covered * (1.0 + scatter) - delay, 0.0, 1.0);
	COLOR = vec4(0.0, 0.0, 0.0, smoothstep(0.0, 1.0, fade));
}
