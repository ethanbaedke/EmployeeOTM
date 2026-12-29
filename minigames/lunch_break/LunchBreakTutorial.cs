using Godot;
using System;

/// <summary>
/// A scientist runs into a zone, stands in it while it fills with their color until it's captured (faster
/// than in the real game) and earns a point, then runs back out.
/// </summary>
public partial class LunchBreakTutorial : MiniGameTutorialScene
{
    [Export]
    private Scientist _scientist;
    [Export]
    private CaptureArea _captureArea;
    [Export]
    private Camera2D _camera;

    private enum Phase
    {
        Waiting,
        RunIn,
        Capturing,
        RunOut,
        Done,
    }

    // Seconds standing still before running into the zone.
    private const float RUN_START_TIME = 0.6f;
    // Seconds to capture the zone. The real game takes 2, too long for the tutorial.
    private const float CAPTURE_TIME = 0.7f;
    // Where the scientist stops after leaving, measured from the zone's center. Far enough to stand clear of it.
    private const float EXIT_OFFSET = 260.0f;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;

    private Phase _phase = Phase.Waiting;
    private bool _pointAwarded = false;

    public override void _Ready()
    {
        base._Ready();

        _captureArea.CaptureTime = CAPTURE_TIME;
        UpdateCamera();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        float zoneX = _captureArea.GlobalPosition.X;

        // A point the moment the zone is captured. (The real game awards points for held zones once a bar.)
        if (_pointAwarded == false && _captureArea.ControllingScientist == _scientist)
        {
            _pointAwarded = true;
            MiniGame.DisplayPointAwardEffect(_scientist, 1, GetPlayerPrimaryColor(0));
        }

        switch (_phase)
        {
            case Phase.Waiting:
                if (time >= RUN_START_TIME)
                {
                    _phase = Phase.RunIn;
                }
                break;
            case Phase.RunIn:
                if (RunTo(_scientist, zoneX))
                {
                    _phase = Phase.Capturing;
                }
                break;
            case Phase.Capturing:
                if (_captureArea.ControllingScientist == _scientist)
                {
                    _phase = Phase.RunOut;
                }
                break;
            case Phase.RunOut:
                if (RunTo(_scientist, zoneX + EXIT_OFFSET))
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
    }
}
