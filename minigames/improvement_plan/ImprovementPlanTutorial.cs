using Godot;
using System;

/// <summary>
/// The boss runs at a scientist, who runs back and jumps over them. The boss turns around, catches the
/// scientist, and puts them in a cage, where they swear.
/// </summary>
public partial class ImprovementPlanTutorial : MiniGameTutorialScene
{
    // The first player scientist.
    [Export]
    private Scientist _boss;
    // The second player scientist.
    [Export]
    private Scientist _runner;
    [Export]
    private Camera2D _camera;

    private enum BossPhase
    {
        Waiting,
        RunRight,
        Overshoot,
        RunLeft,
        Done,
    }

    private enum RunnerPhase
    {
        Waiting,
        RunLeft,
        Jumping,
        Landed,
    }

    // Seconds both stand still before running at each other.
    private const float RUN_START_TIME = 0.7f;
    // How far apart (center to center) the scientists are when the runner jumps. A short hop (jump not held)
    // from here clears the boss, without hanging in the air so long that the boss catches the runner mid-air.
    private const float JUMP_DISTANCE = 260.0f;
    // Seconds the boss keeps running right after the runner is past them, before turning around. Long enough for\n    // the runner to land first, so they're caught on the ground.
    private const float BOSS_OVERSHOOT_TIME = 0.2f;
    // Like the real game: the caged scientist swears more often than the default.
    private const float SWEAR_EFFECT_OFFSET_Y = -110.0f;
    private const float CAGED_SWEAR_INTERVAL = 0.6f;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;

    private PackedScene _pipCageScene = GD.Load<PackedScene>("res://entities/pip_cage.tscn");
    private BossPhase _bossPhase = BossPhase.Waiting;
    private RunnerPhase _runnerPhase = RunnerPhase.Waiting;
    private float _jumpTime = 0.0f;
    private float _overshootEndTime = 0.0f;

    public override void _Ready()
    {
        base._Ready();

        // Like the real game: the boss is singled out, and cages people instead of stunning them.
        _boss.SetSingledOut(true);
        _boss.CanBeStunned = false;
        _boss.CanStunOthers = false;
        _boss.ScientistCollided += OnBossCollided;
        _runner.ScientistCollided += (Scientist other) =>
        {
            if (other == _boss)
            {
                OnBossCollided(_runner);
            }
        };

        UpdateCamera();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        UpdateRunner(time, delta);
        UpdateBoss(time);
        UpdateCamera();
    }

    private void UpdateRunner(float time, double delta)
    {
        switch (_runnerPhase)
        {
            case RunnerPhase.Waiting:
                if (time >= RUN_START_TIME)
                {
                    _runnerPhase = RunnerPhase.RunLeft;
                }
                break;
            case RunnerPhase.RunLeft:
                _runner.SetMovementDirection(-1.0f);
                if (_runner.GlobalPosition.X - _boss.GlobalPosition.X <= JUMP_DISTANCE)
                {
                    _runner.Jump(true, delta);
                    _jumpTime = time;
                    _runnerPhase = RunnerPhase.Jumping;
                }
                break;
            case RunnerPhase.Jumping:

                // Let go once over the boss, so the runner drifts to a stop instead of running off.
                if (_runner.GlobalPosition.X < _boss.GlobalPosition.X)
                {
                    _runner.SetMovementDirection(0.0f);
                }
                if (time > _jumpTime && _runner.IsOnFloor())
                {
                    _runnerPhase = RunnerPhase.Landed;
                }
                break;
            case RunnerPhase.Landed:
                _runner.SetMovementDirection(0.0f);
                break;
        }
    }

    private void UpdateBoss(float time)
    {
        switch (_bossPhase)
        {
            case BossPhase.Waiting:
                if (time >= RUN_START_TIME)
                {
                    _bossPhase = BossPhase.RunRight;
                }
                break;
            case BossPhase.RunRight:
                _boss.SetMovementDirection(1.0f);
                if (_runner.GlobalPosition.X < _boss.GlobalPosition.X)
                {
                    _overshootEndTime = time + BOSS_OVERSHOOT_TIME;
                    _bossPhase = BossPhase.Overshoot;
                }
                break;
            case BossPhase.Overshoot:
                if (time >= _overshootEndTime)
                {
                    _bossPhase = BossPhase.RunLeft;
                }
                break;
            case BossPhase.RunLeft:
                _boss.SetMovementDirection(-1.0f);
                break;
            case BossPhase.Done:
                _boss.SetMovementDirection(0.0f);
                break;
        }
    }

    // Like the real game: whoever the boss touches is caged, can't move, and swears.
    private void OnBossCollided(Scientist other)
    {
        if (other != _runner || _bossPhase == BossPhase.Done)
        {
            return;
        }
        _bossPhase = BossPhase.Done;

        HeldItem pipCage = _pipCageScene.Instantiate<HeldItem>();
        _runner.AddChild(pipCage);
        _runner.SetIgnoreInput(true);
        _runner.CanBeStunned = false;
        _runner.CanStunOthers = false;

        SwearEffect swearEffect = new SwearEffect();
        swearEffect.TrickleInterval = CAGED_SWEAR_INTERVAL;
        swearEffect.Position = new Vector2(0.0f, SWEAR_EFFECT_OFFSET_Y);
        _runner.AddChild(swearEffect);
    }

    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);
    }
}
