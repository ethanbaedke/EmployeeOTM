// Slowly drifts the colours of the picture. The office wall is recognised by its exact colour, so that it can drift less
// than everything else, or not at all.
// Colourful things (players, items) sway around their own hue and get richer, all by the same amount so that players
// stay as distinct from each other as they were. Plain things (platforms, furniture, the wall) have no hue to sway, so they pick
// up a tint that travels across the screen instead. Brightness never changes.
// ColorDrift drives strength, hue_shift and tint_phase.
shader_type canvas_item;
render_mode unshaded;

uniform sampler2D screen_texture : hint_screen_texture, filter_nearest, repeat_disable;

// How much the wall drifts. 0 keeps it plain, 1 drifts it as much as everything else.
uniform float wall_amount : hint_range(0.0, 1.0) = 0.5;
// Must match the colour in mini_game_background.tscn. ColorDrift.WallColorOverride replaces it for other backgrounds.
uniform vec3 wall_color : source_color = vec3(0.78431374, 0.7019608, 0.6039216);
// How different a colour has to be from the wall to start drifting, and to drift fully.
uniform float wall_tolerance_start : hint_range(0.0, 0.5) = 0.02;
uniform float wall_tolerance_end : hint_range(0.0, 0.5) = 0.12;
// Direction the tint travels in, and how many full trips through the colours fit across the height of the screen.
uniform float tint_angle_degrees : hint_range(-180.0, 180.0) = 25.0;
uniform float tint_spread : hint_range(0.0, 3.0) = 0.5;

group_uniforms Driven;
// 0 leaves the picture alone.
uniform float strength : hint_range(0.0, 1.0) = 0.0;
// In radians.
uniform float hue_shift = 0.0;
uniform float saturation = 1.0;
uniform float tint_amount = 0.0;
uniform float tint_phase = 0.0;

void fragment() {
	vec3 original = textureLod(screen_texture, SCREEN_UV, 0.0).rgb;

	// Split into brightness (x) and colour (yz), so the colour can be turned and scaled on its own.
	float luma = dot(original, vec3(0.299, 0.587, 0.114));
	vec2 chroma = vec2(
		dot(original, vec3(0.596, -0.274, -0.322)),
		dot(original, vec3(0.211, -0.523, 0.312)));
	float plain = 1.0 - smoothstep(0.08, 0.2, length(chroma));

	float c = cos(hue_shift);
	float s = sin(hue_shift);
	chroma = mat2(vec2(c, s), vec2(-s, c)) * chroma * saturation;

	// Black outlines and white text stay as they are.
	float midtone = smoothstep(0.08, 0.25, luma) * (1.0 - smoothstep(0.75, 0.95, luma));
	vec2 p = (SCREEN_UV - 0.5) * vec2(SCREEN_PIXEL_SIZE.y / SCREEN_PIXEL_SIZE.x, 1.0);
	float along = dot(p, vec2(cos(radians(tint_angle_degrees)), sin(radians(tint_angle_degrees))));
	// The wave keeps the bands of tint from being straight.
	float wave = 0.12 * sin(p.y * 5.0 + tint_phase * TAU * 0.7) + 0.08 * sin(p.x * 4.0 - tint_phase * TAU * 0.4);
	float tint_angle = (along * tint_spread + wave + tint_phase) * TAU;
	chroma += vec2(cos(tint_angle), sin(tint_angle)) * tint_amount * plain * midtone;

	vec3 drifted = vec3(
		luma + 0.956 * chroma.x + 0.621 * chroma.y,
		luma - 0.272 * chroma.x - 0.647 * chroma.y,
		luma - 1.106 * chroma.x + 1.703 * chroma.y);

	float not_wall = smoothstep(wall_tolerance_start, wall_tolerance_end, distance(original, wall_color));
	float amount = strength * mix(wall_amount, 1.0, not_wall);
	COLOR = vec4(mix(original, clamp(drifted, 0.0, 1.0), amount), 1.0);
}
