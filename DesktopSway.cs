using Godot;

// Slowly drifts and tilts the whole screen on smooth noise, to keep it alive: the desktop, the window and the game in it
// all move together. The CRT display is on its own canvas layer, so it stays still.
// Runs in real time, so slow motion doesn't affect it, but holds still while the game is paused.
public partial class DesktopSway : Node
{
    // Rows of the noise read for each part of the movement, far enough apart to be unrelated.
    private const float NOISE_ROW_X = 0.0f;
    private const float NOISE_ROW_Y = 100.0f;
    private const float NOISE_ROW_ROTATION = 200.0f;

    // The most real time to move through in one frame, so a hitch or a pause doesn't skip ahead.
    private const float MAX_STEP = 0.1f;

    [Export]
    private OtmDesktop _desktop;
    // The furthest the screen moves along each axis, in pixels.
    [Export]
    private float _distance = 3.84f;
    // The furthest the screen tilts to either side, in degrees.
    [Export]
    private float _rotationDegrees = 0.136f;
    // How fast it moves outside mini-games and as they start, in noise units per second (about one drift per unit).
    [Export]
    private float _startSpeed = 0.38f;
    // How fast it moves once a mini-game reaches its average game time.
    [Export]
    private float _endSpeed = 0.54f;

    private FastNoiseLite _noise;
    // How far along the noise the movement is.
    private float _phase = 0.0f;
    private ulong _lastTicksUsec = 0;

    public override void _Ready()
    {
        base._Ready();

        _noise = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            FractalType = FastNoiseLite.FractalTypeEnum.None,
            Frequency = 1.0f,
            Seed = (int)GD.Randi(),
        };
        _lastTicksUsec = Time.GetTicksUsec();
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        GetViewport().CanvasTransform = Transform2D.Identity;
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        ulong now = Time.GetTicksUsec();
        float realDelta = Mathf.Min((now - _lastTicksUsec) / 1000000.0f, MAX_STEP);
        _lastTicksUsec = now;
        // Adding up the movement, instead of using time * speed, means changing the speed never makes it jump.
        _phase += Mathf.Lerp(_startSpeed, _endSpeed, OtmScreenEffects.Instance.MiniGameProgress) * realDelta;

        Vector2 offset = new Vector2(_noise.GetNoise2D(_phase, NOISE_ROW_X), _noise.GetNoise2D(_phase, NOISE_ROW_Y)) * _distance;
        float maxAngle = Mathf.DegToRad(_rotationDegrees);
        float angle = _noise.GetNoise2D(_phase, NOISE_ROW_ROTATION) * maxAngle;

        // When the game covers the screen, enlarge it just enough that its edges never come into view.
        // Always sized for the furthest movement, so it doesn't pulse.
        Vector2 center = GetViewport().GetVisibleRect().Size / 2.0f;
        float coveringScale = 1.0f + (center.X * Mathf.Sin(maxAngle) + _distance) / center.Y;
        float scale = Mathf.Lerp(1.0f, coveringScale, _desktop.ZoomAmount);

        // Tilt and scale around the center of the screen, then move.
        GetViewport().CanvasTransform = new Transform2D(angle, Vector2.One * scale, 0.0f, center + offset) * new Transform2D(0.0f, -center);
    }
}
