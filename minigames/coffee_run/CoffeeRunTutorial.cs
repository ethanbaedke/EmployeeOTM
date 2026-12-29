using Godot;
using System;

/// <summary>
/// A scientist runs through a full coffee pot, picking up a cup, stops just past it for a moment,
/// then carries the cup through a manager and stops just past them.
/// </summary>
public partial class CoffeeRunTutorial : MiniGameTutorialScene
{
    [Export]
    private Scientist _scientist;
    [Export]
    private CoffeePot _coffeePot;
    [Export]
    private HeldItemRecipient _recipient;
    [Export]
    private Camera2D _camera;

    private enum Phase
    {
        Waiting,
        RunToPot,
        PauseAtPot,
        RunToRecipient,
        Done,
    }

    // Seconds standing still before running to the pot, so viewers can take in the scene first.
    private const float RUN_START_TIME = 0.7f;
    // Seconds standing just past the pot with the coffee before running on.
    private const float POT_PAUSE_TIME = 0.3f;
    // Where the scientist stops, measured from the pot's and the manager's centers. Far enough that the
    // scientist's sprite stands just clear of theirs.
    private const float POT_STOP_OFFSET = 85.0f;
    private const float RECIPIENT_STOP_OFFSET = 75.0f;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;
    // How far ahead of the scientist the camera looks, and the range it pans across.
    private const float CAMERA_LEAD = 120.0f;
    private const float CAMERA_MIN_X = 80.0f;
    private const float CAMERA_MAX_X = 240.0f;

    private Phase _phase = Phase.Waiting;
    private float _pauseEndTime = 0.0f;

    public override void _Ready()
    {
        base._Ready();

        _coffeePot.FillInstantly();
        _recipient.HeldItemRecieved += OnCoffeeDelivered;

        UpdateCamera();
        // Start in place instead of sliding in from the scene's origin.
        _camera.ResetSmoothing();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        switch (_phase)
        {
            case Phase.Waiting:
                if (time >= RUN_START_TIME)
                {
                    _phase = Phase.RunToPot;
                }
                break;
            case Phase.RunToPot:
                if (RunTo(_scientist, _coffeePot.GlobalPosition.X + POT_STOP_OFFSET))
                {
                    _phase = Phase.PauseAtPot;
                    _pauseEndTime = time + POT_PAUSE_TIME;
                }
                break;
            case Phase.PauseAtPot:
                if (time >= _pauseEndTime)
                {
                    _phase = Phase.RunToRecipient;
                }
                break;
            case Phase.RunToRecipient:
                if (RunTo(_scientist, _recipient.GlobalPosition.X + RECIPIENT_STOP_OFFSET))
                {
                    _phase = Phase.Done;
                }
                break;
        }

        UpdateCamera();
    }


    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);
        float x = Mathf.Clamp(_scientist.GlobalPosition.X + CAMERA_LEAD, CAMERA_MIN_X, CAMERA_MAX_X);
        _camera.GlobalPosition = new Vector2(x, _camera.GlobalPosition.Y);
    }

    private void OnCoffeeDelivered(Scientist deliverer)
    {
        MiniGame.DisplayPointAwardEffect(deliverer, 1, GetPlayerPrimaryColor(0));
    }
}
