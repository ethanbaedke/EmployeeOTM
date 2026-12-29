using Godot;
using System;

/// <summary>
/// The ball is served from above the net to one team's side. One of the team's scientists runs under it and jumps
/// to hit it back over the net, while their teammate stands watching.
/// </summary>
public partial class RecessTutorial : MiniGameTutorialScene
{
    // The first player scientist.
    [Export]
    private Scientist _hitter;
    // The second player scientist.
    [Export]
    private Scientist _teammate;
    [Export]
    private Volleyball _ball;
    [Export]
    private Camera2D _camera;

    private enum Phase
    {
        Waiting,
        Served,
        Jumping,
        Hit,
    }

    // Seconds the ball hangs above the net before it's served, like the real game.
    private const float SERVE_TIME = 0.5f;
    // The ball falls faster than in the real game, and is served harder, so it comes down far enough from the
    // net for the hit to carry it over in a low arc that stays in view.
    private const float BALL_GRAVITY_SCALE = 1.2f;
    private static readonly Vector2 SERVE_VELOCITY = new Vector2(-450.0f, -250.0f);
    // The ball's velocity as it comes off the hitter's head. Set directly, since the bounce off a moving
    // scientist varies too much to reliably clear the net without flying far above the view.
    private static readonly Vector2 HIT_VELOCITY = new Vector2(590.0f, -700.0f);
    // Where the hitter waits for the ball: just left of where it comes down, so it comes off their head toward
    // the net.
    private const float HITTER_X = -275.0f;
    // The hitter jumps once the falling ball drops below this height, so their head meets it on the way up.
    private const float JUMP_BALL_Y = -405.0f;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 960.0f;
    // The bottom of the view, just inside the ground's solid bottom.
    private const float VIEW_BOTTOM_Y = 30.0f;
    // Space kept above the ball when it rises near the top of the view, so the camera follows it up.
    private const float BALL_HEADROOM = 12.0f;
    private const float BALL_RADIUS = 39.0f;

    private Phase _phase = Phase.Waiting;
    private float _cameraTopY = float.MaxValue;

    public override void _Ready()
    {
        base._Ready();

        // Hangs in place until served, like the real game.
        _ball.ProcessMode = ProcessModeEnum.Disabled;
        _ball.GravityScale = BALL_GRAVITY_SCALE;
        _ball.BodyEntered += OnBallBodyEntered;

        UpdateCamera();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        _teammate.SetMovementDirection(0.0f);

        switch (_phase)
        {
            case Phase.Waiting:
                if (time >= SERVE_TIME)
                {
                    _ball.ProcessMode = ProcessModeEnum.Inherit;
                    _ball.LinearVelocity = SERVE_VELOCITY;
                    _phase = Phase.Served;
                }
                break;
            case Phase.Served:
                RunTo(_hitter, HITTER_X);
                if (_ball.LinearVelocity.Y > 0.0f && _ball.GlobalPosition.Y > JUMP_BALL_Y)
                {
                    _hitter.Jump(true, delta);
                    _phase = Phase.Jumping;
                }
                break;
            case Phase.Jumping:
                _hitter.SetMovementDirection(0.0f);
                _hitter.Jump(false, delta);
                break;
            case Phase.Hit:
                _hitter.SetMovementDirection(0.0f);
                break;
        }

        UpdateCamera();
    }

    private void OnBallBodyEntered(Node body)
    {
        if (body == _hitter && _phase == Phase.Jumping)
        {
            // Runs after the ball's own bounce off the scientist, so this replaces it.
            _ball.LinearVelocity = HIT_VELOCITY;
            _phase = Phase.Hit;
        }
    }

    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);
        float visibleHeight = GetViewportRect().Size.Y / _camera.Zoom.Y;

        // Rest on the ground, and rise to keep the ball in view after it's hit. Never comes back down.
        float viewTop = VIEW_BOTTOM_Y - visibleHeight;
        if (_phase == Phase.Hit)
        {
            _cameraTopY = Mathf.Min(_cameraTopY, _ball.GlobalPosition.Y - BALL_RADIUS - BALL_HEADROOM);
            viewTop = Mathf.Min(viewTop, _cameraTopY);
        }
        _camera.GlobalPosition = new Vector2(_camera.GlobalPosition.X, viewTop + visibleHeight / 2.0f);
    }
}
