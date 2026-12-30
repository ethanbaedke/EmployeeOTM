shader_type canvas_item;

// Turns the picture off and on like an old CRT screen. It squashes into a bright line across the middle, the line
// shrinks to a dot, and the dot goes out. Turning on is the same in reverse.

uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_linear;

// 0 shows the screen untouched, 1 is fully black, and 2 is untouched again.
uniform float progress : hint_range(0.0, 2.0) = 0.0;
// The size of the screen in pixels, whatever size it's drawn at.
uniform vec2 resolution = vec2(1920.0, 1080.0);
// How thick the line is, and how wide the dot is, in pixels.
uniform float line_thickness = 10.0;
// The color the picture turns as it becomes a line.
uniform vec3 line_color : source_color = vec3(1.0, 1.0, 1.0);
// How far through turning off the picture has become a line.
uniform float line_at : hint_range(0.05, 0.9) = 0.5;
// How far through turning off the line has become a dot. Must be later than line_at. The dot shrinks for the rest.
uniform float dot_at : hint_range(0.1, 0.95) = 0.85;

void fragment() {
	// Turning on runs the same steps backwards.
	float off = progress > 1.0 ? 2.0 - progress : progress;
	float squash = smoothstep(0.0, line_at, off);
	float narrow = smoothstep(line_at, dot_at, off);
	float vanish = clamp((off - dot_at) / (1.0 - dot_at), 0.0, 1.0);

	// The size of the picture, as a fraction of the screen.
	vec2 smallest = vec2(line_thickness) / resolution;
	vec2 size = mix(vec2(1.0), smallest, vec2(narrow, squash)) * (1.0 - vanish);

	vec3 color = vec3(0.0);
	vec2 from_center = SCREEN_UV - 0.5;
	if (off < 1.0 && all(lessThanEqual(abs(from_center), size * 0.5))) {
		color = texture(screen_texture, from_center / size + 0.5).rgb;
		// Only brightens near the end, so it's a bright line and not a flash of the whole screen.
		color = mix(color, line_color, smoothstep(0.6, 1.0, squash));
	}
	COLOR = vec4(color, 1.0);
}
