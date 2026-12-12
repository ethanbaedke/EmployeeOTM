// Cartoon water for Office Flood. Draws a flat-coloured body with smooth, rolling wave crests,
// a bold outline and a foam band along the surface. Edges are crisp (smoothed over a single
// pixel), with no gradients or lighting.
//
// The wave crests reach the top of the rect and the troughs dip below it, so the water never
// looks higher than its collision shape.
shader_type canvas_item;

// Size of the drawn rect in pixels (the sprite's scale), so waves are measured in pixels.
uniform vec2 rect_size = vec2(1920.0, 200.0);

uniform vec4 body_color : source_color = vec4(0.23, 0.55, 0.92, 1.0);
uniform vec4 deep_color : source_color = vec4(0.16, 0.42, 0.80, 1.0);
uniform vec4 foam_color : source_color = vec4(0.86, 0.95, 1.0, 1.0);
uniform vec4 outline_color : source_color = vec4(0.06, 0.13, 0.29, 1.0);

// Main rolling wave.
uniform float wave_height = 16.0;
uniform float wave_length = 160.0;
uniform float wave_speed = 70.0;
// Smaller wave moving the other way, so the surface doesn't look like it just slides sideways.
uniform float ripple_height = 6.0;
uniform float ripple_length = 95.0;
uniform float ripple_speed = 45.0;

uniform float outline_width = 6.0;
uniform float foam_width = 8.0;
// Distance below the surface where the darker deep colour starts, following the waves.
uniform float deep_depth = 45.0;

// Animation frames per second. Stepping the animation keeps it "pixely" and cartoonish.
// 0 animates smoothly.
uniform float animation_fps = 12.0;

// Height of the surface above its lowest point at x, in pixels. Rounded, rolling crests.
float surface_height(float x, float t) {
    float wave = 0.5 + 0.5 * cos((x - t * wave_speed) * TAU / wave_length);
    float ripple = 0.5 + 0.5 * cos((x + t * ripple_speed) * TAU / ripple_length);
    return wave * wave_height + ripple * ripple_height;
}

// Coverage from 0 to 1 across a one-pixel band around where value crosses zero, to smooth
// the stair-stepping on curved edges while keeping them crisp.
float edge(float value) {
    return clamp(value / max(fwidth(value), 0.0001) + 0.5, 0.0, 1.0);
}

void fragment() {
    float t = TIME;
    if (animation_fps > 0.0) {
        t = floor(t * animation_fps) / animation_fps;
    }

    vec2 pixel = UV * rect_size;

    // Pixels below the top of the rect to the surface at this column.
    float max_height = wave_height + ripple_height;
    float surface_y = max_height - surface_height(pixel.x, t);
    float depth = pixel.y - surface_y;

    if (depth < -1.0) {
        discard;
    }

    vec4 color = mix(body_color, deep_color, edge(depth - deep_depth));

    color = mix(foam_color, color, edge(depth - outline_width - foam_width));
    color = mix(outline_color, color, edge(depth - outline_width));
    color.a *= edge(depth);

    COLOR = color;
}
