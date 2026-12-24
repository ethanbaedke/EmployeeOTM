using Godot;
using System;

// Big "Get Ready" text across the middle of the screen, shown while everyone waits for the music to start the match.
// Rocks back and forth and pulses in size the whole time it's shown.
public partial class GetReadyLabel : Label
{
    [Export]
    private float _fadeDuration = 0.4f;
    // Furthest it tips each way, in degrees, and seconds for a full rock back and forth.
    [Export]
    private float _rockAngle = 6.0f;
    [Export]
    private float _rockPeriod = 1.6f;
    // Largest and smallest scale, and seconds for a full grow and shrink.
    [Export]
    private float _maxScale = 1.1f;
    [Export]
    private float _minScale = 0.95f;
    [Export]
    private float _pulsePeriod = 0.8f;

    private Tween _fadeTween = null;
    private float _time = 0.0f;

    public void SetShown(bool shown)
    {
        _fadeTween?.Kill();
        _fadeTween = CreateTween();
        _fadeTween.TweenProperty(this, "modulate:a", shown ? 1.0f : 0.0f, _fadeDuration);
    }

    public override void _Ready()
    {
        base._Ready();

        Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);
        // Rock and scale around the middle of the screen.
        Resized += () => PivotOffset = Size / 2.0f;
        PivotOffset = Size / 2.0f;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        _time += (float)delta;
        RotationDegrees = Mathf.Sin(_time * Mathf.Tau / _rockPeriod) * _rockAngle;
        float pulse = (Mathf.Sin(_time * Mathf.Tau / _pulsePeriod) + 1.0f) / 2.0f;
        Scale = Vector2.One * Mathf.Lerp(_minScale, _maxScale, pulse);
    }
}
