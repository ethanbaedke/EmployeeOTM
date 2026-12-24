shader_type canvas_item;

// How much of the sprite has been used up, from 0 to 1. It fades away from the top down as this rises.
uniform float progress : hint_range(0.0, 1.0) = 0.0;
// Height of the soft edge between the faded and visible parts, as a fraction of the sprite.
uniform float softness = 0.15;

void fragment() {
	// Stretched past 1 so the soft edge has left the bottom once fully used up.
	float edge = progress * (1.0 + softness);
	COLOR.a *= smoothstep(edge - softness, edge, UV.y);
}
