using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;

/// <summary>
/// Introduces the players at the start of a match. As the curtains open, each one is launched out from behind one of
/// them, lands a little short of their place on stage, and slides the rest of the way.
/// </summary>
public partial class Introduction : Node2D
{
    [Export]
    private AnimationPlayer _animPlayer;
    [Export]
    private PackedScene _scientistScene;
    // Where the players' feet end up, from left to right.
    [Export]
    private Marker2D[] _places;
    // In the same order as _places. Each fades in once its player lands, and follows them.
    [Export]
    private Label[] _nameLabels;
    // Holds everything that takes part in physics, which only exists while the introduction is showing.
    // Sits behind the curtains.
    [Export]
    private Node2D _actors;
    // Darkens the stage, except where the spotlights on the players shine. Sits behind the players, who are
    // always in a spotlight, and the curtains, which are darkened on their own so the
    // spotlights don't light them up. The animation darkens both as the curtains open.
    [Export]
    private ColorRect _darkness;

    // The scientists are this much bigger than in mini-games.
    private const float SCIENTIST_SCALE = 2.27f;
    // Off the left and right sides of the screen.
    private const float LEFT_START_X = -150.0f;
    private const float RIGHT_START_X = 2070.0f;
    // The solid ground, but not other scientists, since players can cross paths on their way in.
    private const uint GROUND_COLLISION_MASK = 1;
    // Seconds until the first player lands in their place, and between each one after that.
    private const float FIRST_LANDING_TIME = 2.5f;
    private const float LANDING_INTERVAL = 0.4f;
    // Seconds from the last landing until the introduction is over. Leaves time to read the names.
    private const float END_DELAY = 2.0f;
    private const float NAME_FADE_DURATION = 0.25f;
    // Between the bottom of a name and the player's feet.
    private const float NAME_HEIGHT = 260.0f;
    // Half the width and height of the pool of light on the floor. Flattened, since the floor is seen at an angle.
    private static readonly Vector2 SPOTLIGHT_RADII = new Vector2(150.0f, 42.0f);
    // Seconds for a spotlight to fade in, starting when its player is launched.
    private const float SPOTLIGHT_FADE_DURATION = 1.0f;
    // Above the screen.
    private const float SPOTLIGHT_SOURCE_Y = -60.0f;
    // Spotlights come from anywhere across this width, but at least this far to the side of their player's place.
    private const float SPOTLIGHT_SOURCE_WIDTH = 1920.0f;
    private const float MINIMUM_SPOTLIGHT_LEAN = 300.0f;
    // From a player's feet to their middle, and how high they must be for their spotlight to aim there, not at their feet.
    private const float PLAYER_MIDDLE_HEIGHT = 118.0f;
    private const float AIM_AT_MIDDLE_HEIGHT = 100.0f;
    // The players stand 385 apart.
    private const float MAXIMUM_NAME_WIDTH = 360.0f;

    // How fast players with the shortest and longest way to go are launched upward. The rest are in between.
    private const float NEAREST_LAUNCH_SPEED = 1600.0f;
    private const float FARTHEST_LAUNCH_SPEED = 2200.0f;
    private const float NEAREST_DISTANCE = 530.0f;
    private const float FARTHEST_DISTANCE = 1690.0f;
    // How quickly players slow down as they slide. Can't be more than Scientist.MAX_GROUND_ACCELERATION, which limits
    // how quickly a scientist follows its movement direction.
    private const float SLIDE_DECELERATION = 5500.0f;
    private const float LOST_STEPS = 1.25f;

    private MatchData _matchData;
    // In the same order as _places. Null until they come in.
    private Scientist[] _scientists = new Scientist[4];
    // Which curtain each comes from, and when they land.
    private bool[] _fromLeft = new bool[4];
    private float[] _landingTimes = new float[4];
    // Where each player's spotlight comes from.
    private float[] _spotlightSources = new float[4];
    // How fast each was launched sideways, and how fast they're going now, which only drops once they land.
    private float[] _launchSpeeds = new float[4];
    private float[] _speeds = new float[4];
    private bool _playing = false;
    private float _elapsed = 0.0f;

    public async Task PlayIntroduction(MatchData matchData)
    {
        OTMLogger.Instance.Info(this, "Playing introduction.");

        if (matchData.Employees.Length != 4)
        {
            OTMLogger.Instance.Error(this, "Expected employee data array of size 4 for introduction.");
            return;
        }

        ClearActors();
        _matchData = matchData;
        AddFloor();
        for (int i = 0; i < 4; i++)
        {
            _nameLabels[i].Text = matchData.GetScoreName(i);
            matchData.Employees[i].EmpColor.StyleName(_nameLabels[i]);
            _nameLabels[i].FitTextToWidth(MAXIMUM_NAME_WIDTH);
        }
        PickSides();
        SetLandingTimes();
        PickSpotlightSources();
        _elapsed = 0.0f;
        _playing = true;

        _animPlayer.Play("base");
        await this.WaitSeconds(FIRST_LANDING_TIME + (_places.Length - 1) * LANDING_INTERVAL + END_DELAY);
    }

    /// <summary>Hides the introduction and removes its players, so they don't get in the way of the mini-games.</summary>
    public void EndIntroduction()
    {
        Visible = false;
        ClearActors();
    }

    private void ClearActors()
    {
        _playing = false;
        foreach (Node actor in _actors.GetChildren())
        {
            // Not queued, so they're gone before a mini-game is set up in the same spot.
            actor.Free();
        }
        for (int i = 0; i < 4; i++)
        {
            _scientists[i] = null;
            _nameLabels[i].Visible = false;
        }
        UpdateSpotlights();
    }

    private void AddFloor()
    {
        StaticBody2D floor = new StaticBody2D();
        RectangleShape2D shape = new RectangleShape2D { Size = new Vector2(4000.0f, 200.0f) };
        floor.AddChild(new CollisionShape2D { Shape = shape });
        floor.Position = new Vector2(960.0f, _places[0].Position.Y + shape.Size.Y / 2.0f);
        _actors.AddChild(floor);
        // Lets dust land on the floor.
        GroundOccluders.AddToScene(floor, this);
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);

        if (_playing == false)
        {
            return;
        }

        _elapsed += (float)delta;
        for (int i = 0; i < 4; i++)
        {
            if (_scientists[i] == null)
            {
                if (_elapsed >= GetEntranceTime(i))
                {
                    AddScientist(i);
                }
                continue;
            }
            UpdateScientist(i, (float)delta);
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        for (int i = 0; i < 4; i++)
        {
            if (_scientists[i] != null)
            {
                Label label = _nameLabels[i];
                label.Position = _scientists[i].Position - new Vector2(label.Size.X / 2.0f, NAME_HEIGHT + label.Size.Y);
            }
        }
        if (_playing)
        {
            UpdateSpotlights();
        }
    }

    // Picks random places for the spotlights to come from, spread out across the top of the screen.
    // None are right above their player's place, so they all shine at an angle.
    private void PickSpotlightSources()
    {
        float sectionWidth = SPOTLIGHT_SOURCE_WIDTH / _spotlightSources.Length;
        bool allLean;
        do
        {
            // One in each section of the screen, in a random order.
            int[] sections = Enumerable.Range(0, _spotlightSources.Length).OrderBy(_ => GD.Randf()).ToArray();
            allLean = true;
            for (int i = 0; i < _spotlightSources.Length; i++)
            {
                _spotlightSources[i] = (sections[i] + GD.Randf()) * sectionWidth;
                allLean &= Mathf.Abs(_spotlightSources[i] - _places[i].Position.X) >= MINIMUM_SPOTLIGHT_LEAN;
            }
        }
        while (allLean == false);
    }

    // Points a spotlight at each player on their way in or in place. Its light lands on the floor behind them while
    // they're in the air, and at their feet once they've landed.
    private void UpdateSpotlights()
    {
        Vector2[] sources = new Vector2[4];
        Vector2[] targets = new Vector2[4];
        // Spotlights without a size are off.
        Vector2[] radii = new Vector2[4];
        float[] strengths = new float[4];
        for (int i = 0; i < 4; i++)
        {
            if (_scientists[i] != null)
            {
                float floorY = _places[i].Position.Y;
                Vector2 source = new Vector2(_spotlightSources[i], SPOTLIGHT_SOURCE_Y);
                Vector2 aim = _scientists[i].Position;
                aim.Y -= PLAYER_MIDDLE_HEIGHT * Mathf.Clamp((floorY - aim.Y) / AIM_AT_MIDDLE_HEIGHT, 0.0f, 1.0f);
                // Carry on through the player, down to the floor.
                float lightX = source.X + (aim.X - source.X) * (floorY - source.Y) / (aim.Y - source.Y);

                sources[i] = source;
                targets[i] = new Vector2(lightX, floorY);
                radii[i] = SPOTLIGHT_RADII;
                strengths[i] = Mathf.Clamp((_elapsed - GetEntranceTime(i)) / SPOTLIGHT_FADE_DURATION, 0.0f, 1.0f);
            }
        }

        ShaderMaterial material = (ShaderMaterial)_darkness.Material;
        material.SetShaderParameter("sources", sources);
        material.SetShaderParameter("targets", targets);
        material.SetShaderParameter("radii", radii);
        material.SetShaderParameter("strengths", strengths);
    }

    // Picks a random curtain for each player, with at least one player behind each.
    private void PickSides()
    {
        // Each bit is a player. Leaves out 0 and 15, which would put everyone on the same side.
        int sides = GD.RandRange(1, 14);
        for (int i = 0; i < _fromLeft.Length; i++)
        {
            _fromLeft[i] = (sides & (1 << i)) != 0;
        }
    }

    // Players with farther to go come in first, so they mostly stay clear of those already in place.
    private void SetLandingTimes()
    {
        int[] order = Enumerable.Range(0, _places.Length).OrderByDescending(GetDistance).ToArray();
        for (int i = 0; i < order.Length; i++)
        {
            _landingTimes[order[i]] = FIRST_LANDING_TIME + i * LANDING_INTERVAL;
        }
    }

    private float GetStartX(int index)
    {
        return _fromLeft[index] ? LEFT_START_X : RIGHT_START_X;
    }

    // 1 for moving right, or -1 for moving left.
    private float GetDirection(int index)
    {
        return _fromLeft[index] ? 1.0f : -1.0f;
    }

    private float GetDistance(int index)
    {
        return Mathf.Abs(_places[index].Position.X - GetStartX(index));
    }

    private float GetEntranceTime(int index)
    {
        return _landingTimes[index] - GetAirTime(GetUpwardLaunchSpeed(index));
    }

    private float GetUpwardLaunchSpeed(int index)
    {
        return Mathf.Remap(GetDistance(index), NEAREST_DISTANCE, FARTHEST_DISTANCE, NEAREST_LAUNCH_SPEED, FARTHEST_LAUNCH_SPEED);
    }

    // Seconds until a scientist launched upward at the given speed is back on the floor.
    private static float GetAirTime(float upwardSpeed)
    {
        float gravity = (float)Scientist.GRAVITY;
        float maxFallSpeed = (float)Scientist.MAX_FALL_SPEED;
        float height = upwardSpeed * upwardSpeed / (2.0f * gravity);
        float riseTime = upwardSpeed / gravity;
        // Falls speed up until they reach the maximum.
        float maxSpeedHeight = maxFallSpeed * maxFallSpeed / (2.0f * gravity);
        if (height <= maxSpeedHeight)
        {
            return riseTime * 2.0f;
        }
        return riseTime + maxFallSpeed / gravity + (height - maxSpeedHeight) / maxFallSpeed;
    }

    // The sideways speed that covers the distance to the player's place, partly in the air and partly sliding.
    private float GetSidewaysLaunchSpeed(int index)
    {
        // Solves distance = speed * airTime + speed^2 / (2 * SLIDE_DECELERATION).
        float distance = GetDistance(index);
        // Moving in physics steps cuts the flight and slide short by a bit over one step.
        float lostTime = LOST_STEPS / Engine.PhysicsTicksPerSecond;
        float airTime = GetAirTime(GetUpwardLaunchSpeed(index)) - lostTime;
        return SLIDE_DECELERATION * (Mathf.Sqrt(airTime * airTime + 2.0f * distance / SLIDE_DECELERATION) - airTime);
    }

    private void AddScientist(int index)
    {
        // The crowd cheers as the first player jumps out.
        if (_scientists.All(scientist => scientist == null))
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Cheer);
        }

        EmployeeData employee = _matchData.Employees[index];
        Scientist scientist = _scientistScene.Instantiate<Scientist>();
        // Only the looks, since employee data would come with a controller.
        scientist.ApplyAppearance(employee.EmployeeTexture, employee.EmpColor);
        scientist.Scale = Vector2.One * SCIENTIST_SCALE;
        scientist.CollisionLayer = 0;
        scientist.CollisionMask = GROUND_COLLISION_MASK;
        scientist.Position = new Vector2(GetStartX(index), _places[index].Position.Y);

        float speed = GetSidewaysLaunchSpeed(index);
        _launchSpeeds[index] = speed;
        _speeds[index] = speed;
        // Scientists slow down in the air unless they're moving at their own top speed.
        scientist.SpeedFactor = speed / (float)Scientist.MAX_GROUND_SPEED;
        float direction = GetDirection(index);
        scientist.SetMovementDirection(direction);
        scientist.Velocity = new Vector2(speed * direction, -GetUpwardLaunchSpeed(index));

        _actors.AddChild(scientist);
        _scientists[index] = scientist;
    }

    private void UpdateScientist(int index, float delta)
    {
        Scientist scientist = _scientists[index];
        if (scientist.IsOnFloor())
        {
            if (_nameLabels[index].Visible == false)
            {
                FadeInName(_nameLabels[index]);
            }

            // Ease off the movement rather than letting go, which would stop them right away.
            _speeds[index] = Mathf.MoveToward(_speeds[index], 0.0f, SLIDE_DECELERATION * delta);
            scientist.SetMovementDirection(GetDirection(index) * _speeds[index] / _launchSpeeds[index]);
        }
    }

    private void FadeInName(Label label)
    {
        label.Modulate = Colors.Transparent;
        label.Visible = true;
        CreateTween().TweenProperty(label, "modulate", Colors.White, NAME_FADE_DURATION);
    }
}
