using Godot;
using System;

/// <summary>
/// A scientist jumps up a zigzag of platforms while the water rises below them, much faster than in the real game.
/// The water swallows the platforms the scientist leaves behind, but never catches up to them.
/// </summary>
public partial class OfficeFloodTutorial : MiniGameTutorialScene
{
    // The first player scientist.
    [Export]
    private Scientist _climber;
    // The platforms climbed in order, starting with the one the scientist stands on.
    [Export]
    private Node2D[] _platforms = new Node2D[0];
    // Moved so its position is the water's surface.
    [Export]
    private Node2D _water;
    [Export]
    private Camera2D _camera;

    private enum Phase
    {
        Waiting,
        Jumping,
        Done,
    }

    // Seconds standing still before the first jump, and before the water starts rising.
    private const float START_TIME = 0.5f;
    // Where the scientist lands on each platform after the first, relative to the platform's center. Each is on
    // the part of the platform not under the next one, so the jump after it goes straight up past its edge.
    private static readonly float[] LANDING_OFFSETS_X = { -105.0f, 120.0f, -60.0f };
    // How far the scientist's feet must be above the next platform before moving over it, so it doesn't clip
    // the platform's corner.
    private const float CLEARANCE = 8.0f;
    // Half the height of a dirt platform.
    private const float PLATFORM_HALF_HEIGHT = 32.0f;
    // Scientists must be in the air at least this long before a touch down counts as landing.
    private const float MIN_AIR_TIME = 0.1f;
    // How close to its landing spot the scientist must be before jumping again. Any farther and it could hit its head
    // on the platform it's jumping to.
    private const float LANDING_TOLERANCE = 6.0f;

    // Much faster than the real game's water, so it rises noticeably in the short loop. It starts just below the
    // bottom platform, rises fast enough to stay in view as the camera follows the scientist up, and slows down
    // toward the end, so it never catches up with them.
    private const float WATER_START_Y = 50.0f;
    private const float WATER_START_SPEED = 400.0f;
    private const float WATER_DECELERATION = 125.0f;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;
    // How much of the water the camera keeps in view as it rises.
    private const float WATER_SHOWN = 60.0f;
    // Space kept above the scientist's head at the highest point it has reached.
    private const float HEADROOM = 8.0f;
    private const float SCIENTIST_HEIGHT = 96.0f;

    private Phase _phase = Phase.Waiting;
    // The platform the current jump lands on.
    private int _targetPlatform = 1;
    private float _jumpTime = 0.0f;
    // The highest the top of the scientist's head has been, so the camera doesn't drop back after each jump.
    private float _highestHeadY = float.MaxValue;

    public override void _Ready()
    {
        base._Ready();

        _water.GlobalPosition = new Vector2(_water.GlobalPosition.X, WATER_START_Y);
        UpdateCamera();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        switch (_phase)
        {
            case Phase.Waiting:
                if (time >= START_TIME)
                {
                    StartJump(time, delta);
                }
                break;
            case Phase.Jumping:
                UpdateJump(time, delta);
                break;
            case Phase.Done:
                _climber.SetMovementDirection(0.0f);
                break;
        }

        float waterRiseTime = Mathf.Max(time - START_TIME, 0.0f);
        float waterRise = WATER_START_SPEED * waterRiseTime - 0.5f * WATER_DECELERATION * waterRiseTime * waterRiseTime;
        _water.GlobalPosition = new Vector2(_water.GlobalPosition.X, WATER_START_Y - waterRise);

        UpdateCamera();
    }

    private void StartJump(float time, double delta)
    {
        _climber.Jump(true, delta);
        _jumpTime = time;
        _phase = Phase.Jumping;
    }

    private void UpdateJump(float time, double delta)
    {
        // Hold jump for a full-height jump, which is needed to reach the next platform.
        _climber.Jump(false, delta);

        Node2D platform = _platforms[_targetPlatform];
        float platformTop = platform.GlobalPosition.Y - PLATFORM_HALF_HEIGHT;
        float targetX = platform.GlobalPosition.X + LANDING_OFFSETS_X[_targetPlatform - 1];

        if (_climber.IsOnFloor())
        {
            _climber.SetMovementDirection(0.0f);
            if (time - _jumpTime >= MIN_AIR_TIME && WalkTo(targetX))
            {
                _targetPlatform++;
                if (_targetPlatform < _platforms.Length)
                {
                    StartJump(time, delta);
                }
                else
                {
                    _phase = Phase.Done;
                }
            }
            return;
        }

        // Go straight up until clear of the next platform, then steer over it.
        if (_climber.GlobalPosition.Y > platformTop - CLEARANCE)
        {
            _climber.SetMovementDirection(0.0f);
            return;
        }

        // Let go in time to drift to a stop on the target.
        float speed = _climber.Velocity.X;
        float remaining = targetX - _climber.GlobalPosition.X;
        float brakingDistance = speed * speed / (2.0f * (float)Scientist.MAX_AIR_ACCELERATION);
        float stopDistance = speed * remaining > 0.0f ? brakingDistance : 0.0f;
        _climber.SetMovementDirection(Mathf.Abs(remaining) > stopDistance ? Mathf.Sign(remaining) : 0.0f);
    }

    // Finishes getting to the landing spot on foot. Returns true once there.
    private bool WalkTo(float targetX)
    {
        float speed = _climber.Velocity.X;
        float remaining = targetX - _climber.GlobalPosition.X;
        float brakingDistance = speed * speed / (2.0f * (float)Scientist.MAX_GROUND_DECELERATION);
        float stopDistance = speed * remaining > 0.0f ? brakingDistance : 0.0f;
        _climber.SetMovementDirection(Mathf.Abs(remaining) > Mathf.Max(stopDistance, LANDING_TOLERANCE) ? Mathf.Sign(remaining) : 0.0f);
        return Mathf.Abs(remaining) <= LANDING_TOLERANCE;
    }

    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);
        float visibleHeight = GetViewportRect().Size.Y / _camera.Zoom.Y;

        _highestHeadY = Mathf.Min(_highestHeadY, _climber.GlobalPosition.Y - SCIENTIST_HEIGHT);

        // Rise with the water, and further when needed to keep the scientist in view.
        float waterTop = _water.GlobalPosition.Y + WATER_SHOWN - visibleHeight;
        float scientistTop = _highestHeadY - HEADROOM;
        float viewTop = Mathf.Min(waterTop, scientistTop);
        _camera.GlobalPosition = new Vector2(_camera.GlobalPosition.X, viewTop + visibleHeight / 2.0f);
    }
}
