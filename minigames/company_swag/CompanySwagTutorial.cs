using Godot;
using System;

/// <summary>
/// The cannon slides along its rail and fires two swag boxes. The camera follows the first box down to a
/// runner, who steps out from under each box just before it lands.
/// </summary>
public partial class CompanySwagTutorial : MiniGameTutorialScene
{
    [Export]
    private SwagCannon _cannon;
    // Rides in the cannon. The first player scientist.
    [Export]
    private Scientist _cannonScientist;
    // Dodges the boxes. The second player scientist.
    [Export]
    private Scientist _runner;
    [Export]
    private Camera2D _camera;

    // Seconds before anything moves, so viewers can take in the scene first. Everything below is measured from here.
    private const float INTRO_TIME = 0.4f;
    // The cannon's moves: steering right, then back left after the first shot.
    private const float CANNON_RIGHT_START = INTRO_TIME + 0.15f;
    private const float CANNON_RIGHT_END = INTRO_TIME + 0.35f;
    private const float CANNON_LEFT_START = INTRO_TIME + 0.6f;
    private const float CANNON_LEFT_END = INTRO_TIME + 0.8f;
    // When the cannon fires. Half a second apart, the cannon's real fire rate.
    private const float FIRST_SHOT_TIME = INTRO_TIME + 0.45f;
    private const float SECOND_SHOT_TIME = INTRO_TIME + 0.95f;

    // Seconds before a box lands that the runner starts stepping out from under it.
    private const float DODGE_LEAD = 0.25f;
    // Where the runner steps to, relative to the box being dodged. The first dodge lands the runner under
    // where the second box will fall (the second box isn't fired yet when they set off), so they have to
    // move again.
    private const float FIRST_DODGE_OFFSET = -215.0f;
    private const float SECOND_DODGE_OFFSET = -180.0f;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;
    // While framing the cannon, the top of the view sits here: a little above the head of the scientist riding
    // in it (the head reaches about y 41). The camera's height is worked out from this, since how much shows
    // vertically depends on the viewport's shape.
    private const float CANNON_VIEW_TOP_Y = 25.0f;
    // The camera's height while framing the runner on the ground. The camera's limit_bottom also keeps the
    // view from going below the floor.
    private const float CAMERA_BOTTOM_Y = 908.0f;
    // How far below the box the camera looks while following it, so the runner comes into view sooner.
    private const float CAMERA_LEAD = 100.0f;

    private SwagBox _firstBox = null;
    private SwagBox _secondBox = null;
    private float _firstBoxX;
    private float _secondBoxX;
    private float _cameraY = 0.0f;

    public override void _Ready()
    {
        base._Ready();

        _cannonScientist.SetMovementLocked(true);
        _cannon.SwagBoxFired += OnSwagBoxFired;

        UpdateCamera();
        // Start in place instead of sliding in from the scene's origin.
        _camera.ResetSmoothing();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        UpdateCannon(time);
        UpdateRunner(time);
        UpdateCamera();
    }

    private void UpdateCannon(float time)
    {
        int direction = 0;
        if (time >= CANNON_RIGHT_START && time < CANNON_RIGHT_END)
        {
            direction = 1;
        }
        else if (time >= CANNON_LEFT_START && time < CANNON_LEFT_END)
        {
            direction = -1;
        }
        _cannon.SetDirectionalInput(direction);

        if (_firstBox == null && time >= FIRST_SHOT_TIME)
        {
            _cannon.FireSwag();
        }
        else if (_firstBox != null && _secondBox == null && time >= SECOND_SHOT_TIME)
        {
            _cannon.FireSwag();
        }
    }

    private void UpdateRunner(float time)
    {
        if (_secondBox != null && time >= LandTime(SECOND_SHOT_TIME) - DODGE_LEAD)
        {
            RunTo(_runner, _secondBoxX + SECOND_DODGE_OFFSET);
        }
        else if (_firstBox != null && time >= LandTime(FIRST_SHOT_TIME) - DODGE_LEAD)
        {
            RunTo(_runner, _firstBoxX + FIRST_DODGE_OFFSET);
        }
        else
        {
            _runner.SetMovementDirection(0.0f);
        }
    }

    // When a box fired at the given time reaches the runner's feet.
    private float LandTime(float shotTime)
    {
        float fallDistance = _runner.GlobalPosition.Y - _cannon.GetNode<Node2D>("FirePosition").GlobalPosition.Y;
        return shotTime + fallDistance / SwagBox.FALL_SPEED;
    }

    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);

        float visibleHeight = GetViewportRect().Size.Y / _camera.Zoom.Y;
        float topY = CANNON_VIEW_TOP_Y + visibleHeight / 2.0f;

        if (_firstBox == null)
        {
            // Frame the cannon. Recalculated until the first shot, in case the viewport is still resizing.
            _cameraY = topY;
        }
        else
        {
            // Follow the first box down, never back up, then stay on the ground once it's gone.
            float boxY = IsInstanceValid(_firstBox) ? _firstBox.GlobalPosition.Y + CAMERA_LEAD : CAMERA_BOTTOM_Y;
            _cameraY = Mathf.Clamp(Mathf.Max(_cameraY, boxY), topY, CAMERA_BOTTOM_Y);
        }
        _camera.GlobalPosition = new Vector2(_camera.GlobalPosition.X, _cameraY);
    }

    private void OnSwagBoxFired(SwagBox swagBox)
    {
        if (_firstBox == null)
        {
            _firstBox = swagBox;
            _firstBoxX = swagBox.GlobalPosition.X;
        }
        else
        {
            _secondBox = swagBox;
            _secondBoxX = swagBox.GlobalPosition.X;
        }
    }
}
