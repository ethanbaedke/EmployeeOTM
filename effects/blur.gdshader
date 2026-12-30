shader_type canvas_item;

uniform sampler2D screen_texture : hint_screen_texture, filter_linear_mipmap;

uniform float blur_amount : hint_range(0.0, 2.0) = 1.0;
// How bright the blurred screen is. 1 leaves it unchanged.
uniform float brightness : hint_range(0.0, 1.0) = 1.0;

void fragment() {
    COLOR = textureLod(
        screen_texture,
        SCREEN_UV,
        blur_amount
    );
    COLOR.rgb *= brightness;
}