shader_type canvas_item;

// Darkens everything behind it, except where spotlights shine. Each spotlight is a flat pool of light on the
// floor, seen at an angle, with a dimmer beam leading down to it. Put it on a ColorRect, and give positions in the ColorRect's own pixels.

const int SPOTLIGHT_COUNT = 4;

uniform vec4 dark_color : source_color = vec4(0.03, 0.02, 0.05, 0.8);
// How far the lights have gone down, from 0 (nothing is darkened) to 1.
uniform float dimming : hint_range(0.0, 1.0) = 1.0;
// How much of the darkness is left inside a beam.
uniform float beam_darkness : hint_range(0.0, 1.0) = 0.75;
// How wide a beam is where it starts, compared to the pool it leads to.
uniform float beam_start_width : hint_range(0.0, 1.0) = 0.15;
// Where each beam starts.
uniform vec2 sources[SPOTLIGHT_COUNT];
// The middle of each pool.
uniform vec2 targets[SPOTLIGHT_COUNT];
// Half the width and height of each pool. A spotlight with no size is off.
uniform vec2 radii[SPOTLIGHT_COUNT];
// How brightly each spotlight shines, from 0 to 1.
uniform float strengths[SPOTLIGHT_COUNT];

varying vec2 pixel;

void vertex() {
	pixel = VERTEX;
}

void fragment() {
	float darkness = 1.0;
	for (int i = 0; i < SPOTLIGHT_COUNT; i++) {
		if (radii[i].x <= 0.0 || radii[i].y <= 0.0) {
			continue;
		}

		// Edges are only softened by a pixel, to keep them from looking jagged.
		float from_middle = length((pixel - targets[i]) / radii[i]);
		float pool = clamp((1.0 - from_middle) / fwidth(from_middle) + 0.5, 0.0, 1.0);
		darkness = min(darkness, 1.0 - pool * strengths[i]);

		// The beam is worked out one row of pixels at a time, so however far it leans, it ends exactly as wide as the pool.
		float down = (pixel.y - sources[i].y) / (targets[i].y - sources[i].y);
		float middle = mix(sources[i].x, targets[i].x, down);
		float half_width = radii[i].x * mix(beam_start_width, 1.0, down);
		float edge = half_width - abs(pixel.x - middle);
		if (down >= 0.0 && down <= 1.0) {
			float inside = clamp(edge / fwidth(edge) + 0.5, 0.0, 1.0);
			darkness = min(darkness, mix(1.0, beam_darkness, inside * strengths[i]));
		}
	}
	COLOR = vec4(dark_color.rgb, dark_color.a * darkness * dimming);
}
