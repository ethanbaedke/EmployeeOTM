shader_type canvas_item;

uniform vec3 primary = vec3(1.0f, 0.0f, 0.0f);
uniform vec3 secondary = vec3(0.0f, 1.0f, 0.0f);
uniform vec3 tertiary = vec3(0.0f, 0.0f, 1.0f);

uniform vec4 modulation = vec4(1.0f, 1.0f, 1.0f, 1.0f);

// Draws a solid outline around the sprite, used to highlight it. Off while the width is zero.
// The width is in texture pixels. The sprite is drawn that much larger on every side to make room for it,
// which expects a centered sprite that isn't flipped.
uniform vec4 outline_color : source_color = vec4(1.0f, 0.82f, 0.25f, 1.0f);
uniform float outline_width = 0.0f;

// Alpha of the texture at the given UV, counting anything outside the texture as transparent.
#define ALPHA_AT(uv) (texture(TEXTURE, uv).a * step(0.0f, (uv).x) * step((uv).x, 1.0f) * step(0.0f, (uv).y) * step((uv).y, 1.0f))

void vertex() {
	if (outline_width > 0.0f) {
		// Each corner moves outward, and its UV past the texture's edge to match.
		vec2 corner = UV * 2.0f - 1.0f;
		VERTEX += corner * outline_width;
		UV += corner * outline_width * TEXTURE_PIXEL_SIZE;
	}
}

void fragment() {
	vec4 originalColor = vec4(texture(TEXTURE, UV).rgb, ALPHA_AT(UV));
	vec3 finalColor = (primary * originalColor.r) + (secondary * originalColor.g) + (tertiary * originalColor.b);
	vec4 painted = vec4(finalColor, originalColor.a);

	if (outline_width > 0.0f) {
		// The most opaque any pixel is within the outline width, checked in 8 directions.
		vec2 offset = TEXTURE_PIXEL_SIZE * outline_width;
		vec2 diagonal = offset * 0.7071f;
		float nearAlpha = ALPHA_AT(UV + vec2(offset.x, 0.0f));
		nearAlpha = max(nearAlpha, ALPHA_AT(UV - vec2(offset.x, 0.0f)));
		nearAlpha = max(nearAlpha, ALPHA_AT(UV + vec2(0.0f, offset.y)));
		nearAlpha = max(nearAlpha, ALPHA_AT(UV - vec2(0.0f, offset.y)));
		nearAlpha = max(nearAlpha, ALPHA_AT(UV + diagonal));
		nearAlpha = max(nearAlpha, ALPHA_AT(UV - diagonal));
		nearAlpha = max(nearAlpha, ALPHA_AT(UV + vec2(diagonal.x, -diagonal.y)));
		nearAlpha = max(nearAlpha, ALPHA_AT(UV + vec2(-diagonal.x, diagonal.y)));

		// The outline sits behind the sprite, showing only where the sprite is transparent.
		vec4 outline = vec4(outline_color.rgb, outline_color.a * nearAlpha);
		float alpha = painted.a + outline.a * (1.0f - painted.a);
		vec3 color = alpha > 0.0f ? (painted.rgb * painted.a + outline.rgb * outline.a * (1.0f - painted.a)) / alpha : vec3(0.0f);
		painted = vec4(color, alpha);
	}

	COLOR = painted * modulation;
}
