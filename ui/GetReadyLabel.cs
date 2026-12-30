using Godot;
using System;

// Big "Get Ready" text in a computer window in the middle of the screen, shown while everyone waits for the music to start the match.
// Rocks back and forth and pulses in size the whole time it's shown.
public partial class GetReadyLabel : Control
{
    // Fades the window as a whole, so its shadow and outline don't show through it.
    [Export]
    private CanvasGroup _group;
    [Export]
    private RetroWindow _window;
    [Export]
    private Label _label;
    // Room left around the text, inside the window.
    [Export]
    private Vector2 _padding = new Vector2(80.0f, 40.0f);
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
        _group.Visible = true;
        _fadeTween.TweenProperty(_group, "self_modulate:a", shown ? 1.0f : 0.0f, _fadeDuration);
        if (shown == false)
        {
            _fadeTween.TweenCallback(Callable.From(_group.Hide));
        }
    }

    public override void _Ready()
    {
        base._Ready();

        _group.SelfModulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);
        _group.Hide();
        FitWindow();
        // Rock and scale around the middle of the screen.
        Resized += () => PivotOffset = Size / 2.0f;
        PivotOffset = Size / 2.0f;
    }

    // Fits the window around the text, in the middle of the screen.
    private void FitWindow()
    {
        _window.Size = _window.GetSizeForContent(_label.GetCombinedMinimumSize() + _padding * 2.0f);
        _window.Position = ((Size - _window.Size) / 2.0f).Round();
        Rect2 contents = _window.GetContentRect();
        _label.Position = contents.Position;
        _label.Size = contents.Size;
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
