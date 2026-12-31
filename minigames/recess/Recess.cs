using Godot;
using System;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;

public partial class Recess : MiniGame, INameProvider
{
    [Export]
    private Node2D _ballSpawnPoint;
    [Export]
    private Control _textArea;
    [Export]
    private HBoxContainer _scoreParent;
    [Export]
    private Label _leftScoreLabel;
    [Export]
    private Label _rightScoreLabel;
    [Export]
    private Label _messageLabel;
    /// <summary>Real seconds the camera spends zooming in on the ball as it nears the ground.</summary>
    [Export]
    private float _groundZoomDuration = 0.75f;
    /// <summary>Real seconds before the ball hits the ground by which the camera is fully zoomed in.</summary>
    [Export]
    private float _groundZoomHoldDuration = 0.25f;
    /// <summary>Real seconds the camera takes to zoom back out, after the ball lands or is knocked away.</summary>
    [Export]
    private float _groundZoomOutDuration = 0.5f;

    private const int NUM_BALLS = 3;
    // In attract mode, beats a new ball hangs at the spawn point before it's released.
    private const float ATTRACT_SERVE_DELAY_BEATS = 1.0f;
    // Real seconds the ball takes to fade out after it lands.
    private const float BALL_FADE_DURATION = 0.4f;

    private enum BallState
    {
        WAITING_TO_SPAWN,
        WAITING_TO_RELEASE,
        IN_PLAY,
        WAITING_TO_CLEANUP,
    }

    private PackedScene _ballScene = GD.Load<PackedScene>("res://entities/volleyball.tscn");
    private Volleyball _ball;
    private int _ballsRemaining = NUM_BALLS;
    private BallState _ballState = BallState.WAITING_TO_SPAWN;
    // Fades the landed ball out. It's cleaned up once this finishes.
    private Tween _ballFadeTween;
    private int _leftScore = 0;
    private int _rightScore = 0;

    private void SpawnBall()
    {
        _ballsRemaining--;
        _ball = _ballScene.Instantiate<Volleyball>();
        _ball.ProcessMode = ProcessModeEnum.Disabled;
        _ball.Position = _ballSpawnPoint.Position;
        this.AddChild(_ball);
        _ball.GroundHit += OnBallGroundHit;
        _ballState = BallState.WAITING_TO_RELEASE;
    }

    private void ReleaseBall()
    {
        SetGameMusicParameter("BallInPlay", 1.0f);

        _ball.ProcessMode = ProcessModeEnum.Inherit;
        // Serve toward the winning team, who play on the left if they're the first two scientists.
        // Random when they're tied.
        int dir;
        if (_leftScore != _rightScore)
        {
            dir = _leftScore > _rightScore ? -1 : 1;
        }
        else
        {
            dir = GD.RandRange(0, 1) == 0 ? -1 : 1;
        }
        _ball.LinearVelocity = new Vector2(dir * 200.0f, -200.0f);
        _ballState = BallState.IN_PLAY;
    }

    private void OnBallGroundHit()
    {
        if (_ballState != BallState.IN_PLAY)
        {
            return;
        }

        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.BadDing);
        SetGameMusicParameter("BallInPlay", 0.0f);

        if (_ball.GlobalPosition.X > 1920.0f * 0.5f)
        {
            _leftScore++;
        }
        else
        {
            _rightScore++;
        }

        _camera.ZoomOut(_groundZoomOutDuration);
        _ball.Disable();
        _ballState = BallState.WAITING_TO_CLEANUP;

        // Fade the ball out where it landed. Created on the mini-game, since the disabled ball doesn't
        // process its own tweens. Real time, so the camera's slow motion doesn't drag it out.
        _ballFadeTween = CreateTween();
        _ballFadeTween.SetIgnoreTimeScale(true);
        _ballFadeTween.TweenProperty(_ball, "modulate:a", 0.0f, BALL_FADE_DURATION);
    }

    private async void HandleScoreShowIntoBallSpawn()
    {
        // Show score. 
        _leftScoreLabel.Text = _leftScore.ToString();
        _rightScoreLabel.Text = _rightScore.ToString();
        _scoreParent.Visible = true;
        TextAreaIn();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 3.0f);

        // Hide score.
        TextAreaOut();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 1.0f);
        _scoreParent.Visible = false;

        // Show ready message.
        _messageLabel.Text = "Get Ready";
        _messageLabel.Visible = true;
        TextAreaIn();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 2.0f);

        // Hide ready message.
        TextAreaOut();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 1.0f);
        _messageLabel.Visible = false;

        SpawnBall();
    }

    private void TextAreaIn()
    {
        Tween modulateTween = CreateTween();
        modulateTween.TweenProperty(_textArea, "modulate", Colors.White, OtmAudioManager.Instance.GetBeatTime())
        .SetEase(Tween.EaseType.Out)
        .SetTrans(Tween.TransitionType.Quad);
        Tween translateTween = CreateTween();
        _textArea.Position = new Vector2(0.0f, 100.0f);
        translateTween.TweenProperty(_textArea, "position", new Vector2(0.0f, 0.0f), OtmAudioManager.Instance.GetBeatTime())
        .SetEase(Tween.EaseType.Out)
        .SetTrans(Tween.TransitionType.Quad);
    }

    private void TextAreaOut()
    {
        Tween modulateTween = CreateTween();
        modulateTween.TweenProperty(_textArea, "modulate", Colors.Transparent, OtmAudioManager.Instance.GetBeatTime())
        .SetEase(Tween.EaseType.In)
        .SetTrans(Tween.TransitionType.Quad);
        Tween translateTween = CreateTween();
        translateTween.TweenProperty(_textArea, "position", new Vector2(0.0f, -100.0f), OtmAudioManager.Instance.GetBeatTime())
        .SetEase(Tween.EaseType.In)
        .SetTrans(Tween.TransitionType.Quad);
    }

    private async void HandleShowFinalScore()
    {
        SetGameMusicParameter("RecessOver", 1.0f);

        _scientists[0].HeldEmployeeData.MiniGamePointTracker = _leftScore;
        _scientists[1].HeldEmployeeData.MiniGamePointTracker = _leftScore;
        _scientists[2].HeldEmployeeData.MiniGamePointTracker = _rightScore;
        _scientists[3].HeldEmployeeData.MiniGamePointTracker = _rightScore;

        _leftScoreLabel.Text = _leftScore.ToString();
        _rightScoreLabel.Text = _rightScore.ToString();
        _scoreParent.Visible = true;
        TextAreaIn();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 3.0f);

        TextAreaOut();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 1.0f);
        _scoreParent.Visible = false;

        if (_leftScore > _rightScore)
        {
            _leftScoreLabel.Text = "W";
            _rightScoreLabel.Text = "L";
        }
        else
        {
            _leftScoreLabel.Text = "L";
            _rightScoreLabel.Text = "W";
        }
        _scoreParent.Visible = true;
        TextAreaIn();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 3.0f);

        TextAreaOut();
        await this.WaitSeconds(OtmAudioManager.Instance.GetBeatTime() * 1.0f);
        _scoreParent.Visible = false;
    }

    // The employees with the most and fewest stars are on a team together. The left team, who the tutorial shows,
    // always has a real player if there are any.
    protected override EmployeeData[] OrderEmployeesForSlots(EmployeeData[] employees)
    {
        EmployeeData[] slots = BalancedTeams(employees);
        if (IsRealPlayer(slots[0]) == false && IsRealPlayer(slots[1]) == false)
        {
            return new EmployeeData[] { slots[2], slots[3], slots[0], slots[1] };
        }
        return slots;
    }

    // The tutorial shows the left team hitting the ball.
    protected override EmployeeData[] GetFixedTutorialPlayers()
    {
        return GetTutorialTeam(GetTeams()[0]);
    }

    // The first two scientists play on the left, and the last two on the right.
    protected override int[][] GetTeams()
    {
        return new int[][] { new[] { 0, 1 }, new[] { 2, 3 } };
    }

    public static string OTMGetName()
    {
        return "Recess";
    }

    protected override void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        base.OnGameMusicCallback(data);

        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "MiniGameStartCountdown")
            {
                SpawnBall();
            }
            else if (data.MarkerName == "MG_Recess" && _ballState == BallState.WAITING_TO_RELEASE)
            {
                ReleaseBall();
            }
            else if (data.MarkerName == "ScoreDisplay")
            {
                if (_ballsRemaining > 0)
                {
                    HandleScoreShowIntoBallSpawn();
                }
                else
                {
                    HandleShowFinalScore();
                }
            }
        }
    }

    // Attract mode has no music, so the timeline markers that spawn, release and respawn the ball never fire.
    // Spawns a ball and releases it a beat later instead. Bound to a tween so it's dropped if the mini-game is freed.
    private void ServeAttractBall()
    {
        SpawnBall();
        Tween serveTween = CreateTween();
        serveTween.TweenInterval(OtmAudioManager.Instance.GetBeatTime() * ATTRACT_SERVE_DELAY_BEATS);
        serveTween.TweenCallback(Callable.From(ReleaseBall));
    }

    public override async Task StartMiniGame()
    {
        await base.StartMiniGame();

        if (_attractMode)
        {
            ServeAttractBall();
        }
    }

    public override void _Ready()
    {
        base._Ready();

        SetGameMusicParameter("MiniGameIndex", 8.0f);
        SetGameMusicParameter("RecessOver", 0.0f);

        // Teammates can bump into each other without being stunned.
        int[][] teams = GetTeams();
        for (int i = 0; i < teams.Length; i++)
        {
            foreach (int scientistIndex in teams[i])
            {
                _scientists[scientistIndex].StunTeam = i;
            }
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);

        if (_miniGameStarted)
        {
            if (_ballState == BallState.IN_PLAY)
            {
                float timeToHit = _ball.GetTimeToHitGround();
                if (timeToHit < 0.0f)
                {
                    // No ground hit predicted. Treat it as far away so any zoom eases out instead of snapping.
                    timeToHit = float.PositiveInfinity;
                }

                _camera.SetZoomForTimeRemaining(_ball, timeToHit, _groundZoomDuration, _groundZoomHoldDuration, _groundZoomOutDuration);
            }
            else if (_ballState == BallState.WAITING_TO_CLEANUP && !_camera.IsZoomed && !_ballFadeTween.IsRunning())
            {
                _ball.QueueFree();
                _ballState = BallState.WAITING_TO_SPAWN;

                // No score display in attract mode, so serve the next ball straight away.
                if (_attractMode)
                {
                    ServeAttractBall();
                }
            }
        }
    }
}
