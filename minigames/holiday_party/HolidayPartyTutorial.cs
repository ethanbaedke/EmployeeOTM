using Godot;
using System;
using Godot.Collections;

/// <summary>
/// Four arrows fall onto a row of target arrows, half a beat apart, and each is hit perfectly
/// as it lands.
/// </summary>
public partial class HolidayPartyTutorial : MiniGameTutorialScene
{
    [Export]
    private HolidayPartyArrows _arrows;
    [Export]
    private Camera2D _camera;

    // When the first arrow reaches the target row, in seconds, before the arrows add their own timing offset
    // (0.1s). Arrows start fading in two beats before they land.
    private const float FIRST_TARGET_TIME = 1.32f;
    // Each arrow's direction, and when it lands, in beats after the first.
    private static readonly Vector2I[] ARROW_DIRECTIONS =
    {
        new Vector2I(-1, 0),
        new Vector2I(0, 1),
        new Vector2I(0, -1),
        new Vector2I(1, 0),
    };
    private static readonly float[] ARROW_BEATS = { 0.0f, 0.5f, 1.0f, 1.5f };

    // The part of the world kept in view, top to bottom: from where falling arrows start fading in, down to
    // just below the target row (leaving room for the hit animation). The camera's zoom fits this.
    private const float VIEW_TOP_Y = -380.0f;
    private const float VIEW_BOTTOM_Y = 150.0f;

    private Array<HolidayPartyArrowData> _arrowData = new Array<HolidayPartyArrowData>();
    // When each arrow should be pressed, matching the arrows' own target times (which include their timing offset).
    private float[] _pressTimes;
    private int _nextPress = 0;
    // Counted each frame, the same way the arrows count their lifetime, so presses line up with them.
    private float _processTime = 0.0f;

    public override void _Ready()
    {
        base._Ready();

        float beatTime = OtmAudioManager.Instance.GetBeatTime();
        for (int i = 0; i < ARROW_DIRECTIONS.Length; i++)
        {
            _arrowData.Add(new HolidayPartyArrowData(ARROW_DIRECTIONS[i], FIRST_TARGET_TIME + ARROW_BEATS[i] * beatTime));
        }
        _arrows.AddArrows(_arrowData, GetPlayerPrimaryColor(0));

        // Read the target times back from the arrows, so the press times include their timing offset.
        _pressTimes = new float[_arrowData.Count];
        int index = 0;
        foreach (Node child in _arrows.GetChildren())
        {
            if (child is HolidayPartyArrow arrow)
            {
                _pressTimes[index] = arrow.TargetTime;
                index++;
            }
        }

        UpdateCamera();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        UpdateCamera();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        // This runs before the arrows' own _Process, so their lifetime is one frame behind. Pressing once
        // half a frame has passed the target keeps the timing error within half a frame, well inside a perfect hit.
        _processTime += (float)delta;
        if (_nextPress < _pressTimes.Length && _processTime - (float)delta * 0.5f >= _pressTimes[_nextPress])
        {
            _arrows.PressDirection(ARROW_DIRECTIONS[_nextPress]);
            _nextPress++;
        }
    }

    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.Y / (VIEW_BOTTOM_Y - VIEW_TOP_Y));
        _camera.GlobalPosition = new Vector2(_camera.GlobalPosition.X, (VIEW_TOP_Y + VIEW_BOTTOM_Y) / 2.0f);
    }

    public override void _Notification(int what)
    {
        base._Notification(what);

        // Arrow data aren't reference counted, so free them along with the scene.
        if (what == NotificationPredelete)
        {
            foreach (HolidayPartyArrowData data in _arrowData)
            {
                data.Free();
            }
        }
    }
}
