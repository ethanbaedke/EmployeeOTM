using Godot;
using System;

public partial class SwagBox : Area2D
{
    [Signal]
    public delegate void EmployeeHitEventHandler(Scientist scientist);

    /// <summary>How fast boxes fall, in pixels per second.</summary>
    public const float FALL_SPEED = 1000.0f;

    // How long a box takes to fade out after landing on the ground, in seconds.
    private const float LAND_FADE_DURATION = 0.5f;

    // Decides whether this box hits a scientist it touches. If it returns false, the box passes through and keeps falling.
    // Hits every scientist when not set.
    public Func<Scientist, bool> CanHitScientist = null;

    private bool _landed = false;

    private void OnBodyEntered(Node2D body)
    {
        if (_landed || this.IsQueuedForDeletion())
        {
            return;
        }

        if (body is Scientist scientist)
        {
            if (CanHitScientist != null && CanHitScientist(scientist) == false)
            {
                return;
            }

            EmitSignal("EmployeeHit", scientist);
            this.QueueFree();
            return;
        }

        Land();
    }

    // Stops the box on the ground, stops it hitting anything else, and fades it out before freeing it.
    private void Land()
    {
        _landed = true;
        SetDeferred(Area2D.PropertyName.Monitoring, false);

        Tween fadeTween = CreateTween();
        fadeTween.TweenProperty(this, "modulate:a", 0.0f, LAND_FADE_DURATION);
        fadeTween.TweenCallback(Callable.From(QueueFree));
    }

    public override void _Ready()
    {
        base._Ready();

        this.BodyEntered += OnBodyEntered;
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);

        if (_landed)
        {
            return;
        }

        this.Position = new Vector2(this.Position.X, this.Position.Y + (FALL_SPEED * (float)delta));
    }
}
