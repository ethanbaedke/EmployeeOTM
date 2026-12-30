using Godot;
using System;

/// <summary>
/// The joke teller runs at the joke recipient, but a defender runs into them on the ground and knocks them back.
/// The joke teller tries again, jumping, and a second defender jumps into them and knocks them back again.
/// Each bump stuns the defender. Then everyone stands still, with the joke never delivered.
/// </summary>
public partial class UnhingedCoworkerTutorial : MiniGameTutorialScene
{
    // The first player scientist.
    [Export]
    private Scientist _jokeTeller;
    // The second player scientist. Blocks the joke teller on the ground.
    [Export]
    private Scientist _firstHitter;
    // The third player scientist. Jumps to block the joke teller in the air.
    [Export]
    private Scientist _secondHitter;
    [Export]
    private Camera2D _camera;

    private enum Phase
    {
        Waiting,
        FirstRun,
        FirstKnockback,
        SecondRun,
        SecondJump,
        SecondKnockback,
    }

    // Seconds standing still before the joke teller runs, so viewers can take in the scene first.
    private const float RUN_START_TIME = 0.5f;
    // How far from the second hitter (center to center) the joke teller jumps. The second hitter jumps at them
    // at the same moment, so they meet in the air.
    private const float JUMP_DISTANCE = 260.0f;
    // Seconds after landing from the first knockback before the joke teller runs again.
    private const float RECOVER_TIME = 0.15f;
    // Like the real game.
    private const float SWEAR_EFFECT_OFFSET_Y = -110.0f;
    private const float SWEAR_TRICKLE_INTERVAL = 0.5f;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;

    private PackedScene _funnyJokeScene = GD.Load<PackedScene>("res://entities/funny_joke.tscn");
    private Phase _phase = Phase.Waiting;
    private bool _firstHitDone = false;
    private bool _secondHitDone = false;
    private bool _secondHitterJumped = false;
    private float _landTime = 0.0f;

    public override void _Ready()
    {
        base._Ready();

        // Like the real game: the joke teller is singled out, and bumping into them stuns whoever they hit, but
        // never them.
        _jokeTeller.SetSingledOut(true);
        _jokeTeller.CanBeStunned = false;
        _jokeTeller.AddChild(_funnyJokeScene.Instantiate<HeldItem>());

        // Like the real game: the coworker mutters swears the whole time.
        SwearEffect swearEffect = new SwearEffect();
        swearEffect.PlayBurstOnStart = false;
        swearEffect.TrickleInterval = SWEAR_TRICKLE_INTERVAL;
        swearEffect.Position = new Vector2(0.0f, SWEAR_EFFECT_OFFSET_Y);
        _jokeTeller.AddChild(swearEffect);

        _firstHitter.ScientistCollided += (Scientist other) => OnCollided(_firstHitter, other);
        _secondHitter.ScientistCollided += (Scientist other) => OnCollided(_secondHitter, other);
        _jokeTeller.ScientistCollided += (Scientist other) => OnCollided(other, _jokeTeller);

        UpdateCamera();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        UpdateJokeTeller(time, delta);
        UpdateFirstHitter();
        UpdateSecondHitter(delta);
        UpdateCamera();
    }

    private void UpdateJokeTeller(float time, double delta)
    {
        switch (_phase)
        {
            case Phase.Waiting:
                _jokeTeller.SetMovementDirection(0.0f);
                if (time >= RUN_START_TIME)
                {
                    _phase = Phase.FirstRun;
                }
                break;
            case Phase.FirstRun:
                _jokeTeller.SetMovementDirection(-1.0f);
                break;
            case Phase.FirstKnockback:
                _jokeTeller.SetMovementDirection(0.0f);
                if (_landTime == 0.0f && _jokeTeller.IsOnFloor() && _jokeTeller.Velocity.Y >= 0.0f)
                {
                    _landTime = time;
                }
                if (_landTime > 0.0f && time >= _landTime + RECOVER_TIME)
                {
                    _phase = Phase.SecondRun;
                }
                break;
            case Phase.SecondRun:
                _jokeTeller.SetMovementDirection(-1.0f);
                if (_jokeTeller.GlobalPosition.X - _secondHitter.GlobalPosition.X <= JUMP_DISTANCE)
                {
                    _jokeTeller.Jump(true, delta);
                    _phase = Phase.SecondJump;
                }
                break;
            case Phase.SecondJump:
                _jokeTeller.SetMovementDirection(-1.0f);
                _jokeTeller.Jump(false, delta);
                break;
            case Phase.SecondKnockback:
                _jokeTeller.SetMovementDirection(0.0f);
                break;
        }
    }

    // Runs into the joke teller as they set off.
    private void UpdateFirstHitter()
    {
        bool running = _firstHitDone == false && _phase == Phase.FirstRun;
        _firstHitter.SetMovementDirection(running ? 1.0f : 0.0f);
    }

    // Jumps at the joke teller as they jump.
    private void UpdateSecondHitter(double delta)
    {
        if (_secondHitDone)
        {
            _secondHitter.SetMovementDirection(0.0f);
            return;
        }

        if (_secondHitterJumped == false && _phase == Phase.SecondJump)
        {
            _secondHitter.Jump(true, delta);
            _secondHitterJumped = true;
        }
        if (_secondHitterJumped)
        {
            _secondHitter.SetMovementDirection(1.0f);
            _secondHitter.Jump(false, delta);
        }
        else
        {
            _secondHitter.SetMovementDirection(0.0f);
        }
    }

    // A hitter bumps into the joke teller. The bump itself knocks both back and stuns the hitter, like in the real game.
    private void OnCollided(Scientist hitter, Scientist other)
    {
        if (other != _jokeTeller)
        {
            return;
        }

        if (hitter == _firstHitter && _firstHitDone == false && _phase == Phase.FirstRun)
        {
            _firstHitDone = true;
            StopRunning(hitter);
            _phase = Phase.FirstKnockback;
        }
        else if (hitter == _secondHitter && _secondHitDone == false && _phase == Phase.SecondJump)
        {
            _secondHitDone = true;
            StopRunning(hitter);
            _phase = Phase.SecondKnockback;
        }
    }

    private void StopRunning(Scientist hitter)
    {
        hitter.SetMovementDirection(0.0f);
        _jokeTeller.SetMovementDirection(0.0f);
    }
    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);
    }
}
