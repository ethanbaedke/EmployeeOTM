using Godot;
using System;
using System.Collections.Generic;

public partial class AIController : ScientistController
{
    public const float TAKEOFF_TOLERANCE = 12.0f;
    private const float MAX_TAKEOFF_DRIFT = 50.0f;
    public const float BRAKE_MARGIN = 8.0f;
    private const float STUCK_SPEED = 30.0f;
    private const float STUCK_MIN_TIME = 0.2f;
    private const float STUCK_MAX_TIME = 0.5f;

    // Empty when on the target's platform, null when unreachable.
    public List<NavLink> Path { get; private set; } = null;
    public Vector2? Target => _intent.MoveTo;

    private MiniGame _miniGame = null;
    private AIIntent _intent = AIIntent.Idle;
    private NavLink _activeLink = null;
    private NavLink _runUpLink = null;

    private double _stuckTime = 0.0;
    private double _stuckLimit = GD.RandRange(STUCK_MIN_TIME, STUCK_MAX_TIME);
    private float? _unstickDirection = null;

    private readonly Wander _wander = new Wander();

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);

        Scientist scientist = TryGetScientist();
        if (scientist == null) return;

        _miniGame ??= FindMiniGame(scientist);
        NavGraph graph = _miniGame?.NavGraph;
        _intent = graph != null ? _wander.Tick(graph, scientist, delta) : AIIntent.Idle;

        if (graph == null || _intent.MoveTo is not Vector2 target)
        {
            Path = null;
            scientist.SetMovementDirection(0.0f);
            SetDebugText("AI");
            return;
        }

        if (scientist.IsOnFloor())
        {
            _unstickDirection = null;
            UpdateGrounded(scientist, graph, target, delta);
        }
        else
        {
            _stuckTime = 0.0;
            // Knocked off during a run-up, so start it over after landing.
            _runUpLink = null;
            UpdateAirborne(scientist, graph, delta);
        }
    }

    private void UpdateGrounded(Scientist scientist, NavGraph graph, Vector2 target, double delta)
    {
        Vector2 position = scientist.GlobalPosition;
        NavPlatform here = graph.FindPlatformBelow(position);

        _activeLink = null;

        Path = graph.FindPath(here, position.X, graph.FindPlatformBelow(target), target.X);
        // Drop a stale run-up once its jump is no longer next.
        if (Path == null || Path.Count == 0 || Path[0] != _runUpLink)
        {
            _runUpLink = null;
        }

        bool onTargetPlatform = here != null && Path != null && Path.Count == 0;

        if (_intent.HasArrived(graph, position))
        {
            _stuckTime = 0.0;
            scientist.SetMovementDirection(0.0f);
            SetDebugText("idle");
            return;
        }

        if (here == null || Path == null || Path.Count == 0)
        {
            WalkTo(scientist, target.X, AIIntent.ARRIVE_DISTANCE);
            SetDebugText(onTargetPlatform ? $"#{here.Id}" : "no path");
            UnstickIfBlocked(scientist, delta);
            return;
        }

        NavLink next = Path[0];
        if (next.Kind == NavLinkKind.Jump)
        {
            float jumpDirection = Mathf.Sign(next.LandingX - next.TakeoffX);
            bool shouldJump;
            if (next.RunUpX is float runUpX)
            {
                // Anywhere behind the run-up point leaves room to reach full speed.
                if ((position.X - runUpX) * jumpDirection <= TAKEOFF_TOLERANCE)
                {
                    _runUpLink = next;
                }

                if (_runUpLink == next)
                {
                    scientist.SetMovementDirection(jumpDirection);
                }
                else
                {
                    WalkTo(scientist, runUpX, TAKEOFF_TOLERANCE);
                }
                shouldJump = _runUpLink == next && (position.X - next.TakeoffX) * jumpDirection >= 0.0f;
            }
            else
            {
                // Wait until we stop sliding away from the target.
                shouldJump = WalkTo(scientist, next.TakeoffX, TAKEOFF_TOLERANCE)
                    && scientist.Velocity.X * jumpDirection >= -MAX_TAKEOFF_DRIFT;
            }

            if (shouldJump)
            {
                scientist.Jump(true, delta);
                _activeLink = next;
                // Redo the run-up if the jump didn't happen (input ignored).
                _runUpLink = null;
                SteerInAir(scientist, graph, next);
            }
        }
        else
        {
            _activeLink = next;
            scientist.SetMovementDirection(Mathf.Sign(next.LandingX - position.X));
        }
        SetDebugText($"#{next.From.Id}>#{next.To.Id} {(next.Kind == NavLinkKind.Drop ? "drop" : next.RunUpX != null ? "run" : "jump")}");
        UnstickIfBlocked(scientist, delta);
    }

    private void UnstickIfBlocked(Scientist scientist, double delta)
    {
        float direction = scientist.MovementDirection;
        // Real velocity, not Velocity, so being pressed into a wall reads as stopped.
        float speed = Mathf.Abs(scientist.GetRealVelocity().X);
        if (direction == 0.0f || speed > STUCK_SPEED)
        {
            _stuckTime = 0.0;
            return;
        }

        _stuckTime += delta;
        if (_stuckTime < _stuckLimit) return;

        _stuckTime = 0.0;
        _stuckLimit = GD.RandRange(STUCK_MIN_TIME, STUCK_MAX_TIME);
        _activeLink = null;
        _unstickDirection = Mathf.Sign(direction);
        scientist.Jump(true, delta);
    }

    private void UpdateAirborne(Scientist scientist, NavGraph graph, double delta)
    {
        if (_unstickDirection is float unstickDirection)
        {
            if (scientist.Velocity.Y < 0.0f)
            {
                scientist.Jump(false, delta);
            }
            scientist.SetMovementDirection(unstickDirection);
            SetDebugText("unstick");
            return;
        }

        NavLink link = _activeLink;
        if (link == null)
        {
            // Knocked off. Replan on landing.
            scientist.SetMovementDirection(0.0f);
            SetDebugText("falling");
            return;
        }

        if (link.Kind == NavLinkKind.Jump && scientist.Velocity.Y < 0.0f)
        {
            scientist.Jump(false, delta);
        }

        SteerInAir(scientist, graph, link);
        SetDebugText($"#{link.From.Id}>#{link.To.Id} air");
    }

    // Also called on the takeoff frame to match NavGraph's jump trace.
    private static void SteerInAir(Scientist scientist, NavGraph graph, NavLink link)
    {
        Vector2 position = scientist.GlobalPosition;
        float aimX = link.AirAimX(position.X, position.Y + graph.ScientistFeetOffset, graph.ScientistHalfWidth);
        scientist.SetMovementDirection(SteerToward(aimX - position.X, scientist.Velocity.X, (float)Scientist.MAX_AIR_ACCELERATION, BRAKE_MARGIN));
    }

    // Returns true once within tolerance.
    private bool WalkTo(Scientist scientist, float x, float tolerance)
    {
        float offset = x - scientist.GlobalPosition.X;
        if (Mathf.Abs(offset) <= tolerance)
        {
            scientist.SetMovementDirection(0.0f);
            return true;
        }

        scientist.SetMovementDirection(SteerToward(offset, scientist.Velocity.X, (float)Scientist.MAX_GROUND_DECELERATION, tolerance));
        return false;
    }

    // Returns 0 when we need to brake to avoid overshooting.
    public static float SteerToward(float offset, float velocityX, float deceleration, float margin)
    {
        float direction = Mathf.Sign(offset);
        float speedToward = velocityX * direction;
        float stoppingDistance = speedToward > 0.0f ? speedToward * speedToward / (2.0f * deceleration) : 0.0f;
        return Mathf.Abs(offset) <= stoppingDistance + margin ? 0.0f : direction;
    }

    private static MiniGame FindMiniGame(Node node)
    {
        for (Node current = node; current != null; current = current.GetParent())
        {
            if (current is MiniGame miniGame)
            {
                return miniGame;
            }
        }
        return null;
    }
}
