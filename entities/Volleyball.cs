using Godot;
using System;

public partial class Volleyball : RigidBody2D
{
    [Signal]
    public delegate void GroundHitEventHandler();

    [Export]
    private RayCast2D _groundCast;
    [Export]
    private CollisionShape2D _collisionShape;

    // Search limits for the time-to-hit solver.
    private const float MAX_PREDICTION_TIME = 30.0f;
    private const int SOLVER_ITERATIONS = 30;

    /// <summary>
    /// Estimates how many seconds of game time until the ball touches the ground below it, accounting for
    /// gravity, the ball's current vertical velocity, linear damping, and the ball's radius.
    /// Returns -1 if there is no ground below the ball or it will not reach it.
    /// </summary>
    public float GetTimeToHitGround()
    {
        if (_groundCast.IsColliding() == false)
        {
            return -1.0f;
        }

        float distance = _groundCast.GetCollisionPoint().Y - GlobalPosition.Y - GetRadius();
        if (distance <= 0.0f)
        {
            return 0.0f;
        }

        Rid space = GetViewport().FindWorld2D().Space;
        float gravity = (float)PhysicsServer2D.AreaGetParam(space, PhysicsServer2D.AreaParameter.Gravity) * GravityScale;
        float damp = GetTotalLinearDamp(space);
        float velocity = LinearVelocity.Y;

        // Find a time at which the ball is past the ground, then narrow in on the crossing.
        float low = 0.0f;
        float high = 0.25f;
        while (GetFallDistance(high, velocity, gravity, damp) < distance)
        {
            low = high;
            high *= 2.0f;
            if (high > MAX_PREDICTION_TIME)
            {
                return -1.0f;
            }
        }

        for (int i = 0; i < SOLVER_ITERATIONS; i++)
        {
            float mid = (low + high) * 0.5f;
            if (GetFallDistance(mid, velocity, gravity, damp) < distance)
            {
                low = mid;
            }
            else
            {
                high = mid;
            }
        }

        return high;
    }

    public void Disable()
    {
        _groundCast.Enabled = false;
        _collisionShape.SetDeferred("disabled", true);
        this.SetDeferred("process_mode", (int)ProcessModeEnum.Disabled);
    }

    /// <summary>
    /// Downward distance traveled after time t, starting at velocity v, with gravity g and linear damping k.
    /// Uses the closed-form solution of dv/dt = g - k * v, which matches how Godot applies linear damping.
    /// </summary>
    private static float GetFallDistance(float t, float v, float g, float k)
    {
        if (k <= 0.0001f)
        {
            return (v * t) + (0.5f * g * t * t);
        }

        float terminalVelocity = g / k;
        return (terminalVelocity * t) + ((v - terminalVelocity) * (1.0f - Mathf.Exp(-k * t)) / k);
    }

    private float GetTotalLinearDamp(Rid space)
    {
        if (LinearDampMode == DampMode.Replace)
        {
            return LinearDamp;
        }

        float spaceDamp = (float)PhysicsServer2D.AreaGetParam(space, PhysicsServer2D.AreaParameter.LinearDamp);
        return LinearDamp + spaceDamp;
    }

    private float GetRadius()
    {
        if (_collisionShape.Shape is CircleShape2D circle)
        {
            return circle.Radius * Mathf.Abs(GlobalScale.Y);
        }

        return 0.0f;
    }

    private void OnBodyEntered(Node body)
    {
        if (body is Scientist scientist)
        {
            Vector2 forceDir = (this.GlobalPosition - scientist.GlobalPosition).Normalized();
            ApplyImpulse(forceDir * 1250.0f);
            // Scientists in the tutorial are muted.
            if (scientist.SoundEffectsMuted == false)
            {
                OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Impact);
            }
        }
        else if (body is StaticBody2D terrain && terrain.GetCollisionLayerValue(2))
        {
            EmitSignal("GroundHit");
        }
    }

    public override void _Ready()
    {
        base._Ready();

        this.BodyEntered += OnBodyEntered;
    }
}
