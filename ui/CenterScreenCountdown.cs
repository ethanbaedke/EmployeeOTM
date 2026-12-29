using Godot;
using System;

public partial class CenterScreenCountdown : Control
{
	// The middle stretch of the effect, where the text is in the center of the screen and fully visible.
	// Holding the text makes this stretch last longer, so it carries on moving there, just more slowly.
	private const float HOLD_START_PERCENT = 0.4f;
	private const float HOLD_END_PERCENT = 0.6f;

	[Export] private Curve _alphaCurve;
	[Export] private Curve _yPositionCurve;
	[Export] private Label _countdownLabel;
	// Optional. Resized to the width of the text, plus TEXT_BACKGROUND_PADDING on each side, whenever the text changes.
	// Should be anchored to the center, so it stays centered behind the text.
	[Export] private Control _textBackground;

	private const float TEXT_BACKGROUND_PADDING = 120.0f;

	// Starts at 1.0 since the label is hidden at the end of the effect.
	private float _effectPercent = 1.0f;
	private float _effectLength;
	// Extra seconds the middle stretch of the effect takes.
	private float _holdTime = 0.0f;

	public void ShowText(int num, float time)
	{
		ShowText(num.ToString(), time);
	}

	public void ShowText(string text, float time)
	{
		ShowText(text, time, 0.0f);
	}

	// Plays the effect over the given time, plus holdTime extra seconds spent in the middle of it,
	// with the text in the center of the screen.
	public void ShowText(string text, float time, float holdTime)
	{
		_countdownLabel.Text = text;
		FitTextBackground();
		// Resetting percent is how we trigger the effect.
		_effectPercent = 0.0f;
		_effectLength = time;
		_holdTime = holdTime;
	}

	private void FitTextBackground()
	{
		if (_textBackground == null)
		{
			return;
		}

		Font font = _countdownLabel.GetThemeFont("font");
		int fontSize = _countdownLabel.GetThemeFontSize("font_size");
		float textWidth = font.GetStringSize(_countdownLabel.Text, HorizontalAlignment.Left, -1, fontSize).X;
		float halfWidth = textWidth / 2.0f + TEXT_BACKGROUND_PADDING;
		_textBackground.OffsetLeft = -halfWidth;
		_textBackground.OffsetRight = halfWidth;
	}

	public override void _Process(double delta)
	{
		base._Process(delta);

		if (_effectPercent < 1.0)
		{
			float secondsPerPercent = _effectLength;
			if (_effectPercent >= HOLD_START_PERCENT && _effectPercent < HOLD_END_PERCENT)
			{
				float holdStretch = HOLD_END_PERCENT - HOLD_START_PERCENT;
				secondsPerPercent = (holdStretch * _effectLength + _holdTime) / holdStretch;
			}
			_effectPercent += (float)delta / secondsPerPercent;
		}
		else
		{
			_effectPercent = 1.0f;
		}

		double yPos = _yPositionCurve.Sample((float)_effectPercent);
		Position = new Vector2(0.0f, (float)yPos);

		float alpha = _alphaCurve.Sample((float)_effectPercent);
		Modulate = new Color(1.0f, 1.0f, 1.0f, alpha);
	}
}
