using Godot;

// An arrow that floats up and down in a sine wave, to point at something. Set its color with Modulate.
public partial class BobbingArrow : Sprite2D
{
    // How far it moves up and down from where it's placed.
    [Export]
    private float _bobDistance = 8.0f;
    // Seconds to go up and down once.
    [Export]
    private float _bobDuration = 1.0f;

    private Vector2 _restPosition;
    private float _time = 0.0f;

    public override void _Ready()
    {
        base._Ready();

        _restPosition = Position;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        _time = (_time + (float)delta) % _bobDuration;
        Position = _restPosition + new Vector2(0.0f, Mathf.Sin(_time / _bobDuration * Mathf.Tau) * _bobDistance);
    }
}
