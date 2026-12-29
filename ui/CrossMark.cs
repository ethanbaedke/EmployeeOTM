using Godot;
using System;

// A flat, chunky red X that fills its rect, such as one crossing out a loser's name in the tournament bracket.
public partial class CrossMark : Control
{
	private const float STROKE_WIDTH = 6.0f;
	// Drawn around each stroke, so the X reads over any name color.
	private const float OUTLINE_WIDTH = 2.5f;
	private static readonly Color STROKE_COLOR = new Color(0.9f, 0.12f, 0.1f);
	private static readonly Color OUTLINE_COLOR = new Color(0.22f, 0.02f, 0.02f);

	public override void _Ready()
	{
		base._Ready();

		MouseFilter = MouseFilterEnum.Ignore;
		Resized += OnResized;
		OnResized();
	}

	public override void _Draw()
	{
		// Inset so the ends of the strokes, outline included, stay inside the rect.
		float inset = STROKE_WIDTH / 2.0f + OUTLINE_WIDTH;
		Vector2 topLeft = new Vector2(inset, inset);
		Vector2 topRight = new Vector2(Size.X - inset, inset);
		Vector2 bottomLeft = new Vector2(inset, Size.Y - inset);
		Vector2 bottomRight = new Vector2(Size.X - inset, Size.Y - inset);

		// Both outlines first, so neither stroke's outline covers the other stroke where they cross.
		DrawRoundedLine(topLeft, bottomRight, OUTLINE_COLOR, STROKE_WIDTH + OUTLINE_WIDTH * 2.0f);
		DrawRoundedLine(topRight, bottomLeft, OUTLINE_COLOR, STROKE_WIDTH + OUTLINE_WIDTH * 2.0f);
		DrawRoundedLine(topLeft, bottomRight, STROKE_COLOR, STROKE_WIDTH);
		DrawRoundedLine(topRight, bottomLeft, STROKE_COLOR, STROKE_WIDTH);
	}

	// Lines have flat ends, so a circle is drawn on each end to round it off.
	private void DrawRoundedLine(Vector2 from, Vector2 to, Color color, float width)
	{
		DrawLine(from, to, color, width);
		DrawCircle(from, width / 2.0f, color);
		DrawCircle(to, width / 2.0f, color);
	}

	private void OnResized()
	{
		// Scale from the center, for slamming in.
		PivotOffset = Size / 2.0f;
		QueueRedraw();
	}
}
