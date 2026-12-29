// A wall of flat, cartoony flames rising from the bottom edge, with nothing behind them.
// The flames get shorter toward the left and right ends until they burn out, and the bottom edge is eaten away,
// so there are no straight edges.
// They come in three hard-edged bands: outer, middle and inner.
// For a ColorRect or anything else that fills its rect.
shader_type canvas_item;

uniform vec4 outer_color : source_color = vec4(0.86, 0.16, 0.1, 1.0);
uniform vec4 middle_color : source_color = vec4(1.0, 0.5, 0.08, 1.0);
uniform vec4 inner_color : source_color = vec4(1.0, 0.86, 0.25, 1.0);
// How far up the rect the tallest flames can reach, from 0 to 1.
uniform float flame_reach = 0.85;
// How far in from each end the flames take to reach full height, in pixels.
uniform float end_taper = 160.0;
// How far up from the bottom edge the base of the flames can be eaten away, in pixels, so the bottom is ragged too.
uniform float ragged_base = 40.0;
// How far the flames lean from side to side, in pixels.
uniform float flame_sway = 30.0;
// How wide and tall the flame tongues are, in pixels.
uniform vec2 tongue_size = vec2(40.0, 70.0);
// How fast the tongues rise, in tongue heights per second.
uniform float rise_speed = 2.5;
// How much the noise eats into the heat. Higher values make more ragged, shorter tongues.
uniform float noise_strength = 0.6;
// Heat needed for each band. Higher values make that band smaller.
uniform float outer_threshold = 0.12;
uniform float middle_threshold = 0.32;
uniform float inner_threshold = 0.52;

float hash(vec2 p)
{
	return fract(sin(dot(p, vec2(127.1, 311.7))) * 43758.5453);
}

float value_noise(vec2 p)
{
	vec2 cell = floor(p);
	vec2 f = fract(p);
	vec2 u = f * f * (3.0 - 2.0 * f);
	float a = hash(cell);
	float b = hash(cell + vec2(1.0, 0.0));
	float c = hash(cell + vec2(0.0, 1.0));
	float d = hash(cell + vec2(1.0, 1.0));
	return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

// Two octaves, so the tongues have some smaller licks in them.
float flame_noise(vec2 p)
{
	return value_noise(p) * 0.65 + value_noise(p * 2.3 + vec2(17.0, 5.0)) * 0.35;
}

void fragment()
{
	// UV changes by one pixel's worth per pixel, so this is the rect's size in pixels, whatever it's resized to.
	vec2 rect_size = 1.0 / fwidth(UV);
	vec2 pixel = UV * rect_size;

	// The flames are full height away from the ends, and shrink to nothing at them.
	float distance_to_end = min(pixel.x, rect_size.x - pixel.x);
	float end_height = clamp(distance_to_end / end_taper, 0.0, 1.0);

	// Height above the bottom edge, from 0 at the bottom to 1 at the tallest these flames can reach.
	float height = (rect_size.y - pixel.y) / max(rect_size.y * flame_reach * end_height, 0.001);

	// Bend the flames from side to side in waves that travel upward, more the higher they are.
	float wave = (value_noise(vec2(pixel.y / 45.0 + TIME * 3.0, pixel.x / 160.0)) - 0.5) * 2.0;
	vec2 bent = pixel + vec2(wave * flame_sway * clamp(height, 0.0, 1.0), 0.0);

	// Cut tongues out of the heat with noise that rises over time, so the bands have ragged, flickering edges.
	vec2 noise_position = vec2(bent.x / tongue_size.x, bent.y / tongue_size.y + TIME * rise_speed);
	float heat = 1.0 - height - flame_noise(noise_position) * noise_strength;

	vec4 color = vec4(0.0);
	if (heat > inner_threshold)
	{
		color = inner_color;
	}
	else if (heat > middle_threshold)
	{
		color = middle_color;
	}
	else if (heat > outer_threshold)
	{
		color = outer_color;
	}

	// Eat away at the bottom edge, with gaps that flicker over time.
	float base_cut = value_noise(vec2(pixel.x / 35.0, TIME * 4.0)) * ragged_base;
	if (rect_size.y - pixel.y < base_cut)
	{
		color = vec4(0.0);
	}

	// Modulate is applied after this, so fading the flames still works.
	COLOR = color;
}
