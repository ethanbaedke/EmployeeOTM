using Godot;
using System;

/// <summary>
/// A short scripted scene shown looping in a mini-game's tutorial panel, demonstrating its goal.
/// MiniGameTutorial renders it in its own viewport and world, and creates a fresh copy every loop,
/// so each loop plays out from the same starting state.
///
/// Subclasses drive their scientists in UpdateTutorial, using the time since the loop started.
/// Every loop fades in from black at the start and out to black at the end.
/// </summary>
public abstract partial class MiniGameTutorialScene : Node2D
{
    [Signal]
    public delegate void LoopFinishedEventHandler();

    // Seconds before the tutorial restarts. Keep between 2 and 3, around 2.7 on average.
    [Export]
    private float _loopLength = 2.7f;
    // Scientists drawn with the skins and colors of real players. The first shows the loop's player, and each
    // one after it the next player in turn, wrapping around (so with one player, they all look the same).
    [Export]
    protected Scientist[] _playerScientists = new Scientist[0];

    // Seconds to fade in from black at the start of a loop, and out to black at the end.
    private const float FADE_DURATION = 0.15f;
    // Draws over the rest of the tutorial scene. Inside the tutorial's own viewport, so it doesn't
    // compete with the game's canvas layers.
    private const int FADE_LAYER = 100;

    private EmployeeData[] _players = new EmployeeData[0];
    private int _firstPlayer = 0;
    private float _elapsed = 0.0f;
    private bool _loopFinished = false;
    // Time since the loop started, counted each frame rather than each physics step, so the fade is smooth.
    private float _fadeElapsed = 0.0f;
    private ColorRect _fadeRect;

    /// <summary>
    /// Sets the players whose skins and colors are shown, and which of them the first player scientist shows.
    /// Call before adding the scene to the tree.
    /// </summary>
    public void SetPlayers(EmployeeData[] players, int firstPlayer)
    {
        _players = players;
        _firstPlayer = firstPlayer;
    }

    /// <summary>The primary color of the player shown by the given player scientist, for effects such as point awards.</summary>
    protected Color GetPlayerPrimaryColor(int playerScientistIndex)
    {
        EmployeeData player = GetPlayer(playerScientistIndex);
        return player?.EmpColor.PrimaryColor ?? Colors.White;
    }

    private EmployeeData GetPlayer(int playerScientistIndex)
    {
        if (_players.Length == 0)
        {
            return null;
        }
        return _players[(_firstPlayer + playerScientistIndex) % _players.Length];
    }

    // Below this speed, a scientist with no direction held counts as stopped.
    private const float STOPPED_SPEED = 1.0f;
    // How close to its target a scientist must be to stop running there. Without it, a scientist that ends up
    // a few pixels off would keep running back and forth over the target. More than a scientist moves in one
    // physics step at full speed, so overshooting by a step doesn't send it back.
    private const float ARRIVE_TOLERANCE = 15.0f;

    /// <summary>
    /// Runs the scientist toward the target, letting go in time to slide to a stop on it.
    /// Call every physics frame. Returns true once stopped there.
    /// </summary>
    protected static bool RunTo(Scientist scientist, float targetX)
    {
        float speed = scientist.Velocity.X;
        float brakingDistance = speed * speed / (2.0f * (float)Scientist.MAX_GROUND_DECELERATION);
        float remaining = targetX - scientist.GlobalPosition.X;
        // Only brake for speed already heading toward the target.
        float stopDistance = speed * remaining > 0.0f ? brakingDistance : 0.0f;
        bool running = Mathf.Abs(remaining) > Mathf.Max(stopDistance, ARRIVE_TOLERANCE);
        scientist.SetMovementDirection(running ? Mathf.Sign(remaining) : 0.0f);
        return running == false && Mathf.Abs(speed) < STOPPED_SPEED;
    }

    /// <summary>Called every physics frame with the seconds since the loop started.</summary>
    protected abstract void UpdateTutorial(float time, double delta);

    public override void _Ready()
    {
        base._Ready();

        for (int i = 0; i < _playerScientists.Length; i++)
        {
            EmployeeData player = GetPlayer(i);
            if (player != null)
            {
                _playerScientists[i].ApplyAppearance(player.EmployeeTexture, player.EmpColor);
            }
        }

        // Tutorials are silent, and draw in a small viewport, so their scientists mustn't touch the real screen.
        QuietScientists(this);

        // Let dust particles land on the ground.
        GroundOccluders.AddToScene(this, this);

        CanvasLayer fadeLayer = new CanvasLayer();
        fadeLayer.Layer = FADE_LAYER;
        AddChild(fadeLayer);
        _fadeRect = new ColorRect();
        _fadeRect.Color = Colors.Black;
        _fadeRect.MouseFilter = Control.MouseFilterEnum.Ignore;
        _fadeRect.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        fadeLayer.AddChild(_fadeRect);
        UpdateFade();
    }

    private static void QuietScientists(Node node)
    {
        if (node is Scientist scientist)
        {
            scientist.SoundEffectsMuted = true;
            scientist.ScreenEffectsEnabled = false;
        }

        foreach (Node child in node.GetChildren())
        {
            QuietScientists(child);
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        _fadeElapsed += (float)delta;
        UpdateFade();
    }

    private void UpdateFade()
    {
        float fadeIn = 1.0f - Mathf.Clamp(_fadeElapsed / FADE_DURATION, 0.0f, 1.0f);
        float fadeOut = Mathf.Clamp((_fadeElapsed - (_loopLength - FADE_DURATION)) / FADE_DURATION, 0.0f, 1.0f);
        _fadeRect.Color = new Color(0.0f, 0.0f, 0.0f, Mathf.Max(fadeIn, fadeOut));
    }

    // Runs before the scientists' own physics, since they're children of this scene.
    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);

        _elapsed += (float)delta;
        UpdateTutorial(_elapsed, delta);

        if (_loopFinished == false && _elapsed >= _loopLength)
        {
            _loopFinished = true;
            EmitSignal(SignalName.LoopFinished);
        }
    }
}
