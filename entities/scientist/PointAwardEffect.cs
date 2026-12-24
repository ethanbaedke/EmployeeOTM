using Godot;
using System;

// "+N" in the scientist's color, thrown up and out of their head like SwearEffect's words.
// It pops in, arcs under gravity with a little spin, then fades. It flies free of the scientist once thrown.
public partial class PointAwardEffect : Node2D
{
    [Export] private Label _pointLabel;

    private const float LIFETIME = 1.1f;
    // Thrown upward, up to this many degrees either side of straight up.
    private const float SPREAD_DEGREES = 30.0f;
    private const float SPEED_MIN = 450.0f;
    private const float SPEED_MAX = 600.0f;
    private const float GRAVITY = 1100.0f;
    // Starting tilt, in degrees, and spin, in degrees per second.
    private const float TILT_RANGE = 12.0f;
    private const float SPIN_RANGE = 60.0f;
    // Grows past full size, then settles, over the first part of its life.
    private const float POP_START_SCALE = 0.3f;
    private const float POP_PEAK_SCALE = 1.3f;
    private const float POP_GROW_DURATION = 0.1f;
    private const float POP_SETTLE_DURATION = 0.1f;
    // Fraction of its life after which it fades out.
    private const float FADE_START = 0.65f;
    // Draw in front of the map outline (z 2), like SwearEffect.
    private const int Z_INDEX = 3;
    // Where it's thrown from, relative to the scientist's feet: just above their head.
    private static readonly Vector2 START_OFFSET = new Vector2(0.0f, -125.0f);

    private Vector2 _startOffset = START_OFFSET;
    private Vector2 _velocity;
    private float _spin;
    private float _age = 0.0f;

    public void SetNumPoints(int numPoints)
    {
        _pointLabel.Text = $"+{numPoints}";
    }

    // Starts the effect higher by this much, to clear anything shown above the scientist. Call before adding it.
    public void SetRaise(float raise)
    {
        _startOffset += Vector2.Up * raise;
    }

    public void SetColor(Color color)
    {
        _pointLabel.AddThemeColorOverride("font_color", color);
    }

    public override void _Ready()
    {
        base._Ready();

        // Thrown from the scientist, then left to fly on its own.
        Vector2 start = GetParent<Node2D>().GlobalPosition + _startOffset;
        TopLevel = true;
        GlobalPosition = start;
        ZIndex = Z_INDEX;

        // Center the text on this node, so it spins around its middle.
        _pointLabel.Size = _pointLabel.GetMinimumSize();
        _pointLabel.Position = -_pointLabel.Size / 2.0f;

        float angle = Mathf.DegToRad((float)GD.RandRange(-SPREAD_DEGREES, SPREAD_DEGREES));
        _velocity = Vector2.Up.Rotated(angle) * (float)GD.RandRange(SPEED_MIN, SPEED_MAX);
        RotationDegrees = (float)GD.RandRange(-TILT_RANGE, TILT_RANGE);
        _spin = Mathf.DegToRad((float)GD.RandRange(-SPIN_RANGE, SPIN_RANGE));
        Scale = Vector2.One * POP_START_SCALE;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        float dt = (float)delta;
        _age += dt;
        if (_age >= LIFETIME)
        {
            QueueFree();
            return;
        }

        _velocity.Y += GRAVITY * dt;
        GlobalPosition += _velocity * dt;
        Rotation += _spin * dt;

        float scale;
        if (_age < POP_GROW_DURATION)
        {
            scale = Mathf.Lerp(POP_START_SCALE, POP_PEAK_SCALE, _age / POP_GROW_DURATION);
        }
        else
        {
            scale = Mathf.Lerp(POP_PEAK_SCALE, 1.0f, Mathf.Min((_age - POP_GROW_DURATION) / POP_SETTLE_DURATION, 1.0f));
        }
        Scale = Vector2.One * scale;

        float lifePercent = _age / LIFETIME;
        float alpha = lifePercent < FADE_START ? 1.0f : 1.0f - (lifePercent - FADE_START) / (1.0f - FADE_START);
        Modulate = new Color(1.0f, 1.0f, 1.0f, alpha);
    }
}
