using Godot;
using System;
using System.Collections.Generic;

public partial class AIController : ScientistController
{
    // Movement tolerances.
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
    // The running jump whose run-up is under way.
    private NavLink _runUpLink = null;

    // Getting unstuck.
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
            // Knocked off mid-run: start the run-up over after landing.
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

        bool onTargetPlatform = here != null && Path != null && Path.Count == 0;

        if (_intent.HasArrived(graph, position))
        {
            _stuckTime = 0.0;
            scientist.SetMovementDirection(0.0f);
            SetDebugText("idle");
            return;
        }

        // Walk straight at the target.
        if (here == null || Path == null || Path.Count == 0)
        {
            WalkTo(scientist, target.X, AIIntent.ARRIVE_DISTANCE);
            SetDebugText(onTargetPlatform ? $"#{here.Id}" : "no path");
            UnstickIfBlocked(scientist, delta);
            return;
        }

        NavLink next = Path[0];
        if (next.Kind == NavLinkKind.Jump && next.RunUpX is float runUpX)
        {
            float runDirection = Mathf.Sign(next.LandingX - next.TakeoffX);
            // Anywhere behind the run-up point leaves room to reach full speed.
            if ((position.X - runUpX) * runDirection <= TAKEOFF_TOLERANCE)
            {
                _runUpLink = next;
            }

            if (_runUpLink == next)
            {
                scientist.SetMovementDirection(runDirection);
                if ((position.X - next.TakeoffX) * runDirection >= 0.0f)
                {
                    scientist.Jump(true, delta);
                    _activeLink = next;
                    _runUpLink = null;
                }
            }
            else
            {
                WalkTo(scientist, runUpX, TAKEOFF_TOLERANCE);
            }
        }
        else if (next.Kind == NavLinkKind.Jump)
        {
            bool atTakeoff = WalkTo(scientist, next.TakeoffX, TAKEOFF_TOLERANCE);
            // Wait until we stop sliding away from the target.
            float towardTarget = Mathf.Sign((next.To.Left + next.To.Right) / 2.0f - next.TakeoffX);
            bool driftingAway = scientist.Velocity.X * towardTarget < -MAX_TAKEOFF_DRIFT;
            if (atTakeoff && driftingAway == false)
            {
                scientist.Jump(true, delta);
                _activeLink = next;
            }
        }
        else
        {
            // Walk off the edge.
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

        Vector2 position = scientist.GlobalPosition;
        Vector2 velocity = scientist.Velocity;

        if (link.Kind == NavLinkKind.Jump && velocity.Y < 0.0f)
        {
            scientist.Jump(false, delta);
        }

        float aimX = link.AirAimX(position.X, position.Y + graph.ScientistFeetOffset, graph.ScientistHalfWidth);
        scientist.SetMovementDirection(SteerToward(aimX - position.X, velocity.X, (float)Scientist.MAX_AIR_ACCELERATION, BRAKE_MARGIN));
        SetDebugText($"#{link.From.Id}>#{link.To.Id} air");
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
