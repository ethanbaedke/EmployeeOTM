using Godot;
using System;
using Godot.Collections;
using System.Linq;
using System.Reflection.Metadata;
using System.Threading.Tasks;

public partial class FridayLayoffs : MiniGame, INameProvider
{
    private const double HAND_OFF_COOLDOWN = 0.25;
    // "FIRED!" popup.
    private const int FIRED_LABEL_FONT_SIZE = 72;
    private const int FIRED_LABEL_OUTLINE_SIZE = 20;
    private const int FIRED_LABEL_Z_INDEX = 3;
    private const float FIRED_LABEL_START_OFFSET_Y = -60.0f;
    // Animation timings, in real seconds.
    private const float FIRED_SLAM_DURATION = 0.1f;
    private const float FIRED_SETTLE_DURATION = 0.2f;
    private const float FIRED_EXIT_DURATION = 0.15f;
    private const float FIRED_SLAM_START_SCALE = 3.5f;
    private const float FIRED_SLAM_START_ROTATION = -0.5f;
    private const float FIRED_TILT = -0.14f;
    private static readonly Vector2 FIRED_SQUASH_SCALE = new Vector2(1.25f, 0.8f);
    private const float FIRED_IMPACT_SHAKE = 0.6f;
    private const float FIRED_IMPACT_RGB_SPLIT = 1.5f;
    private const float FIRED_IMPACT_RGB_SPLIT_DURATION = 0.4f;
    // Starburst behind the text.
    private const int FIRED_BURST_SPIKE_COUNT = 12;
    private const float FIRED_BURST_OUTER_RADIUS = 200.0f;
    private const float FIRED_BURST_INNER_RADIUS = 140.0f;
    private const float FIRED_BURST_Y_SQUASH = 0.6f;
    private const float FIRED_BURST_OUTLINE_SIZE = 10.0f;

    private PackedScene _pinkSlipScene = GD.Load<PackedScene>("res://entities/pink_slip.tscn");
    private Array<Scientist> _remainingScientists;
    private HeldItem _pinkSlip = null;
    private Scientist _pinkSlipHolder = null;
    private Scientist _pinkSlipHandoffTarget = null;
    private double _handoffCooldown = HAND_OFF_COOLDOWN;
    private bool _canHandoffPinkSlip = true;

    public override async Task StartMiniGame()
    {
        await base.StartMiniGame();

        // Give initial pink slip.
        Scientist initialPinkSlipHolder = GetNextPinkSlipScientist();
        GiveNewPinkSlipToScientist(initialPinkSlipHolder);
    }

    protected override void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        base.OnGameMusicCallback(data);

        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "CountdownToLayoff")
            {
                this.DisplayCenterSceenTextOnBeats(new string[] {"Layoff", "In", "4", "3", "2", "1"}, new int[] {2, 2, 1, 1, 1, 1});
            }
            else if (data.MarkerName == "Layoff")
            {
                HandleFiring();
            }
        }
    }

    private async void HandleFiring()
    {
        _pinkSlipHandoffTarget = null;
        _canHandoffPinkSlip = false;

        // Zoom in on employee getting fired. The camera also slows time.
        _camera.ZoomIn(_pinkSlipHolder, OtmAudioManager.Instance.GetBeatTime() * 2.0f);

        await ToSignal(GetTree().CreateTimer(OtmAudioManager.Instance.GetBeatTime() * 2.0f, ignoreTimeScale:true), SceneTreeTimer.SignalName.Timeout);

        // Fire employee.
        FirePinkSlipHolder();
        await ToSignal(GetTree().CreateTimer(OtmAudioManager.Instance.GetBeatTime() * 2.0f, ignoreTimeScale:true), SceneTreeTimer.SignalName.Timeout);

        // Give points to remaining employees.
        AwardPoints();
        if (_remainingScientists.Count > 1)
        {
            // Zoom in on next holder.
            Scientist nextHolder = GetNextPinkSlipScientist();
            _camera.SwitchTarget(nextHolder, OtmAudioManager.Instance.GetBeatTime() * 2.0f);
            await ToSignal(GetTree().CreateTimer(OtmAudioManager.Instance.GetBeatTime() * 2.0f, ignoreTimeScale:true), SceneTreeTimer.SignalName.Timeout);

            // Give new holder pink slip.
            GiveNewPinkSlipToScientist(nextHolder);
            await ToSignal(GetTree().CreateTimer(OtmAudioManager.Instance.GetBeatTime() * 2.0f, ignoreTimeScale:true), SceneTreeTimer.SignalName.Timeout);

            _camera.ZoomOut(OtmAudioManager.Instance.GetBeatTime());
            _canHandoffPinkSlip = true;
        }
        else
        {
            _camera.ZoomOut(OtmAudioManager.Instance.GetBeatTime());
            await ToSignal(GetTree().CreateTimer(OtmAudioManager.Instance.GetBeatTime() * 4.0f, ignoreTimeScale:true), SceneTreeTimer.SignalName.Timeout);
        }
    }

    private Scientist GetNextPinkSlipScientist()
    {
        // TODO: Select the scientist in first place.
        return _remainingScientists[0];
    }

    private void GiveNewPinkSlipToScientist(Scientist scientist)
    {
        if (_pinkSlipHolder != null)
        {
            OTMLogger.Instance.Error(this, "Attempting to give new scientist pink slip, but a scientist is already holding a pink slip.");
        }
        if (_pinkSlip != null)
        {
            OTMLogger.Instance.Error(this, "Attempting to give new scientist pink slip, but a pink slip instance already exists.");
            return;
        }

        OTMLogger.Instance.Info(this, "Giving pink slip to new scientist.");

        
        _pinkSlipHolder = GetNextPinkSlipScientist();;

        // Create the pink slip.
        _pinkSlip = _pinkSlipScene.Instantiate<HeldItem>();
        _pinkSlipHolder.AddChild(_pinkSlip);
    }

    private void FirePinkSlipHolder()
    {
        if (_pinkSlipHolder != null)
        {
            OTMLogger.Instance.Info(this, "Firing pink slip holder.");

            ShowFiredLabel(_pinkSlipHolder);

            _remainingScientists.Remove(_pinkSlipHolder);
            // Do not destroy the scientist, as we will need the object later.
            _pinkSlipHolder.Visible = false;
            _pinkSlipHolder.ProcessMode = ProcessModeEnum.Disabled;
            _pinkSlipHolder = null;
            _pinkSlip = null;
        }
        else
        {
            OTMLogger.Instance.Error(this, "Attempting to fire pink slip holder but pink slip holder is null.");
            return;
        }
    }

    // Slams a comic-book "FIRED" popup down over the scientist, with a starburst behind it, then pops it away.
    private void ShowFiredLabel(Scientist scientist)
    {
        // The popup isn't a child of the scientist, since the scientist is hidden when fired.
        Node2D labelRoot = new Node2D();
        // Draw in front of the map outline (z 2).
        labelRoot.ZIndex = FIRED_LABEL_Z_INDEX;
        AddChild(labelRoot);
        labelRoot.GlobalPosition = scientist.GlobalPosition + new Vector2(0.0f, FIRED_LABEL_START_OFFSET_Y);

        Node2D burst = CreateFiredBurst(scientist.HeldEmployeeData.EmpColor.PrimaryColor);
        labelRoot.AddChild(burst);

        Label label = new Label();
        label.Text = "FIRED!";
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.AddThemeFontSizeOverride("font_size", FIRED_LABEL_FONT_SIZE);
        label.AddThemeColorOverride("font_color", Colors.White);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", FIRED_LABEL_OUTLINE_SIZE);
        labelRoot.AddChild(label);
        // Center the label on its root.
        label.ResetSize();
        label.Position = -label.Size / 2.0f;

        // Start big, transparent and over-rotated, so it slams down onto the screen.
        labelRoot.Scale = Vector2.One * FIRED_SLAM_START_SCALE;
        labelRoot.Rotation = FIRED_SLAM_START_ROTATION;
        labelRoot.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);
        burst.Scale = Vector2.Zero;

        // Time is slowed while the camera is zoomed in, so everything runs in real time.
        // The whole effect fits in the two beats before points are awarded.
        float totalDuration = OtmAudioManager.Instance.GetBeatTime() * 2.0f;
        float holdDuration = Mathf.Max(totalDuration - FIRED_SLAM_DURATION - FIRED_SETTLE_DURATION - FIRED_EXIT_DURATION, 0.0f);

        Tween tween = labelRoot.CreateTween();
        tween.SetIgnoreTimeScale(true);

        // Slam in, speeding up into the impact.
        tween.TweenProperty(labelRoot, "scale", Vector2.One, FIRED_SLAM_DURATION)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(labelRoot, "rotation", FIRED_TILT, FIRED_SLAM_DURATION)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(labelRoot, "modulate:a", 1.0f, FIRED_SLAM_DURATION * 0.5f);

        // Impact: shake the screen and pop the burst out from behind the text.
        tween.TweenCallback(Callable.From(() =>
        {
            _camera.AddForce(FIRED_IMPACT_SHAKE);
            OtmScreenEffects.Instance.PulseRgbSplit(FIRED_IMPACT_RGB_SPLIT, FIRED_IMPACT_RGB_SPLIT_DURATION);
        }));
        // Squash flat on impact, then spring back.
        tween.Parallel().TweenProperty(labelRoot, "scale", FIRED_SQUASH_SCALE, FIRED_SETTLE_DURATION * 0.3f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(labelRoot, "scale", Vector2.One, FIRED_SETTLE_DURATION * 0.7f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

        tween.TweenInterval(holdDuration);

        // Pop out.
        tween.TweenProperty(labelRoot, "scale", Vector2.Zero, FIRED_EXIT_DURATION)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);

        tween.TweenCallback(Callable.From(labelRoot.QueueFree));

        // The burst pops out from behind the text on impact. Freed along with the popup.
        Tween burstTween = burst.CreateTween();
        burstTween.SetIgnoreTimeScale(true);
        burstTween.TweenInterval(FIRED_SLAM_DURATION);
        burstTween.TweenProperty(burst, "scale", Vector2.One, FIRED_SETTLE_DURATION)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    // Builds a comic-book starburst as a black outline polygon with a coloured fill on top.
    private Node2D CreateFiredBurst(Color fillColor)
    {
        Node2D burst = new Node2D();

        Polygon2D outline = new Polygon2D();
        outline.Color = Colors.Black;
        outline.Polygon = CreateBurstPoints(FIRED_BURST_OUTLINE_SIZE);
        burst.AddChild(outline);

        Polygon2D fill = new Polygon2D();
        fill.Color = fillColor;
        fill.Polygon = CreateBurstPoints(0.0f);
        burst.AddChild(fill);

        return burst;
    }

    // Alternates long spikes and short notches around an ellipse. Grow pushes every point outward.
    private static Vector2[] CreateBurstPoints(float grow)
    {
        int pointCount = FIRED_BURST_SPIKE_COUNT * 2;
        Vector2[] points = new Vector2[pointCount];
        for (int i = 0; i < pointCount; i++)
        {
            float angle = Mathf.Tau * i / pointCount;
            bool isSpike = i % 2 == 0;
            float radius = (isSpike ? FIRED_BURST_OUTER_RADIUS : FIRED_BURST_INNER_RADIUS) + grow;
            points[i] = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * FIRED_BURST_Y_SQUASH);
        }
        return points;
    }

    private void AwardPoints()
    {
        foreach (Scientist scientist in _remainingScientists)
        {
            scientist.HeldEmployeeData.MiniGamePointTracker++;
        }
    }

    private void HandleScientistCollision(Scientist s1, Scientist s2)
    {
        if (_canHandoffPinkSlip == false)
        {
            return;
        }

        if (s1 == _pinkSlipHolder)
        {
            _pinkSlipHandoffTarget = s2;
        }
        else if (s2 == _pinkSlipHolder)
        {
            _pinkSlipHandoffTarget = s1;
        }
    }

    public static string OTMGetName()
    {
        return "Friday Layoffs";
    }

    public override void _Ready()
    {
        base._Ready();

        SetGameMusicParameter("MiniGameIndex", 2.0f);

        _remainingScientists = new Array<Scientist>(_scientists);
        // TODO: Listen for collisions between scientists.
        foreach (Scientist scientist in _remainingScientists)
        {
            scientist.ScientistCollided += (Scientist other) =>
            {
                HandleScientistCollision(scientist, other);
            };
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (_miniGameStarted == false)
        {
            return;
        }

        // Handoff if necessary.
        _handoffCooldown -= delta;
        if (_pinkSlipHandoffTarget != null)
        {
            if (_handoffCooldown <= 0.0)
            {
                _pinkSlip.Reparent(_pinkSlipHandoffTarget);
                _pinkSlipHolder = _pinkSlipHandoffTarget;
                _handoffCooldown = HAND_OFF_COOLDOWN;
            }
            _pinkSlipHandoffTarget = null;
        }
    }
}
