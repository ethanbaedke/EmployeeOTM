using Godot;
using System;

/// <summary>
/// On the upper floor, a scientist pushes a red package into a black gap, which packages fall through. The camera
/// follows it down to the lower floor, where a teammate pushes it onto the red platform and into the red hopper.
/// </summary>
public partial class MailRoomTutorial : MiniGameTutorialScene
{
    // The first player scientist.
    [Export]
    private Scientist _upperScientist;
    // The second player scientist.
    [Export]
    private Scientist _lowerScientist;
    [Export]
    private RigidBody2D _package;
    [Export]
    private Area2D _redHopper;
    [Export]
    private HopperGlow _redGlow;
    [Export]
    private Area2D _blueHopper;
    // Where the check or X pops up over each hopper.
    [Export]
    private Node2D _redHopperIndicatorPosition;
    [Export]
    private Node2D _blueHopperIndicatorPosition;
    [Export]
    private Camera2D _camera;

    private enum Phase
    {
        Waiting,
        UpperPush,
        Falling,
        LowerPush,
        Done,
    }

    // Seconds standing still before the upper scientist pushes.
    private const float PUSH_START_TIME = 0.5f;
    // How hard each scientist runs while pushing (1 is full speed). Slower than full speed so the package drops
    // into the gap, instead of flying across it, and onto the red platform instead of past it.
    private const float UPPER_PUSH_SPEED = 0.35f;
    private const float LOWER_PUSH_SPEED = 0.5f;
    // Packages fall faster than in the real game, so the drop fits in the tutorial.
    private const float PACKAGE_GRAVITY_SCALE = 2.0f;
    // Below this height the package has dropped through the upper floor, and below this one it has dropped
    // through the lower floor's red platform.
    private const float UPPER_FLOOR_BOTTOM_Y = 64.0f;
    private const float LOWER_FLOOR_TOP_Y = 300.0f;
    private const float LOWER_FLOOR_BOTTOM_Y = 364.0f;
    // Seconds after first touching down on the lower floor before the lower scientist pushes it.
    private const float LOWER_PUSH_DELAY = 0.1f;

    // Like the real game's check or X popup over a hopper.
    private const float RESULT_POPUP_SIZE = 0.6f;
    private const float RESULT_POPUP_OFFSET_Y = -40.0f;
    private const float RESULT_POPUP_HOLD_BEATS = 1.0f;
    private static readonly Color RESULT_POPUP_BURST_COLOR = new Color("ffd61f");

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;
    // While framing the upper floor, the top of the view sits here, above the upper scientist's head.
    private const float UPPER_VIEW_TOP_Y = -150.0f;
    // How far below the package the camera looks while following it down. The camera's limit_bottom keeps the
    // view from going below the lower floor.
    private const float CAMERA_LEAD = 100.0f;

    private Texture2D _greenCheckTexture = GD.Load<Texture2D>("res://entities/green_check.svg");
    private Texture2D _redXTexture = GD.Load<Texture2D>("res://entities/red_x.svg");
    private Phase _phase = Phase.Waiting;
    private float _landTime = 0.0f;
    private float _cameraY = 0.0f;

    public override void _Ready()
    {
        base._Ready();

        _package.GravityScale = PACKAGE_GRAVITY_SCALE;
        // Keep the package from tumbling, so it lands flat and stays put instead of being flung on by a corner
        // hitting the ground.
        _package.LockRotation = true;
        _redHopper.BodyEntered += (Node2D body) => OnHopperEntered(body, true);
        _blueHopper.BodyEntered += (Node2D body) => OnHopperEntered(body, false);

        UpdateCamera();
        // Start in place instead of sliding in from the scene's origin.
        _camera.ResetSmoothing();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        bool packageExists = IsInstanceValid(_package);
        float packageY = packageExists ? _package.GlobalPosition.Y : float.MaxValue;

        switch (_phase)
        {
            case Phase.Waiting:
                if (time >= PUSH_START_TIME)
                {
                    _phase = Phase.UpperPush;
                }
                break;
            case Phase.UpperPush:
                _upperScientist.SetMovementDirection(UPPER_PUSH_SPEED);
                // Stop once the package is falling, so the scientist doesn't follow it in.
                if (packageY > 0.0f)
                {
                    _upperScientist.SetMovementDirection(0.0f);
                    _phase = Phase.Falling;
                }
                break;
            case Phase.Falling:
                _upperScientist.SetMovementDirection(0.0f);
                // Landed on the lower floor: it's bounced, so it's now moving up. (Waiting for it to stop bouncing takes too long.)
                if (packageY > UPPER_FLOOR_BOTTOM_Y && packageExists && _package.LinearVelocity.Y < 0.0f)
                {
                    _landTime = time;
                    _phase = Phase.LowerPush;
                }
                break;
            case Phase.LowerPush:
                if (time >= _landTime + LOWER_PUSH_DELAY)
                {
                    _lowerScientist.SetMovementDirection(LOWER_PUSH_SPEED);
                }
                // Stop once the package drops through the red platform, so the scientist doesn't follow it.
                if (packageY > LOWER_FLOOR_TOP_Y)
                {
                    _lowerScientist.SetMovementDirection(0.0f);
                    _phase = Phase.Done;
                }
                break;
            case Phase.Done:
                _lowerScientist.SetMovementDirection(0.0f);
                break;
        }

        UpdateCamera();
    }

    // Like the real game: a check and a flash for the right hopper, an X for the wrong one.
    private void OnHopperEntered(Node2D body, bool isRedHopper)
    {
        if (body != _package)
        {
            return;
        }

        // The tutorial's package is red.
        if (isRedHopper)
        {
            ShowResultPopup(_redHopperIndicatorPosition, _greenCheckTexture);
            _redGlow.Flash();
        }
        else
        {
            ShowResultPopup(_blueHopperIndicatorPosition, _redXTexture);
        }
        _package.QueueFree();
    }

    private void ShowResultPopup(Node2D positionNode, Texture2D icon)
    {
        ComicPopup.Show(
            this,
            positionNode.GlobalPosition + new Vector2(0.0f, RESULT_POPUP_OFFSET_Y),
            icon,
            RESULT_POPUP_BURST_COLOR,
            RESULT_POPUP_SIZE,
            OtmAudioManager.Instance.GetBeatTime() * RESULT_POPUP_HOLD_BEATS);
    }

    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);

        float visibleHeight = GetViewportRect().Size.Y / _camera.Zoom.Y;
        float topY = UPPER_VIEW_TOP_Y + visibleHeight / 2.0f;
        if (_phase == Phase.Waiting || _phase == Phase.UpperPush)
        {
            // Frame the upper floor. Recalculated until the package drops, in case the viewport is still resizing.
            _cameraY = topY;
        }
        else if (IsInstanceValid(_package))
        {
            // Follow the package down, never back up. The camera's limit_bottom stops it at the lower floor.
            _cameraY = Mathf.Max(_cameraY, _package.GlobalPosition.Y + CAMERA_LEAD);
        }
        _camera.GlobalPosition = new Vector2(_camera.GlobalPosition.X, _cameraY);
    }
}
