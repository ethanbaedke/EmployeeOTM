// Draws an employee as a ghost in a single colour, for the afterimages they leave behind.
// Employee textures aren't real colours: red, green and blue mark where the light, dark and middle shades of their colour
// go. Those become shades of the particle's colour here, so faces and clothes can still be made out.
shader_type canvas_item;

// Fades every afterimage at once. Set by Scientist as a mini-game goes on.
uniform float strength : hint_range(0.0, 1.0) = 1.0;
// Grows the afterimages along with an employee who is singled out.
uniform float size = 1.0;
// -1 flips the afterimages to face left, along with the employee.
uniform float mirror = 1.0;
uniform float dark_shade : hint_range(0.0, 1.0) = 0.5;
uniform float middle_shade : hint_range(0.0, 1.0) = 0.8;

varying vec4 particle_color;

void vertex() {
	VERTEX *= vec2(size * mirror, size);
	particle_color = COLOR;
}

void fragment() {
	vec4 marks = texture(TEXTURE, UV);
	float shade = marks.r + marks.g * dark_shade + marks.b * middle_shade;
	COLOR = vec4(particle_color.rgb * min(shade, 1.0), particle_color.a * marks.a * strength);
}
