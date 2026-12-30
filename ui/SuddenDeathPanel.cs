using Godot;
using System;
using System.Threading.Tasks;

/// <summary>
/// The loading screen for sudden death. Works like the fade to black, except it is a panel that rises from the bottom of the screen to the
/// top, and slows down a lot in the middle so its text can be read.
/// Call RiseIn, load sudden death, then call Linger and RiseOut.
/// </summary>
public partial class SuddenDeathPanel : CanvasLayer
{
    // Taller than the screen by at least LINGER_DISTANCE at the top and bottom, so the screen stays covered while it lingers.
    [Export]
    private Control _panel;

    private const float RISE_IN_TIME = 0.4f;
    private const float RISE_OUT_TIME = 0.4f;
    // While lingering, the panel moves from this far below the center of the screen to this far above it.
    private const float LINGER_DISTANCE = 50.0f;
    private const float LINGER_TIME = 1.75f;

    // Where the panel is when its text is in the center of the screen.
    private float _centerY;

    public override void _Ready()
    {
        base._Ready();
        _centerY = _panel.Position.Y;
        Visible = false;
    }

    // The panel covers the whole screen once this returns.
    public async Task RiseIn()
    {
        _panel.Position = new Vector2(_panel.Position.X, _centerY + _panel.Size.Y);
        Visible = true;
        await MoveTo(_centerY + LINGER_DISTANCE, RISE_IN_TIME, Tween.TransitionType.Cubic, Tween.EaseType.Out);
    }

    // Keeps rising slowly, with the screen still covered.
    public async Task Linger()
    {
        await MoveTo(_centerY - LINGER_DISTANCE, LINGER_TIME, Tween.TransitionType.Linear, Tween.EaseType.InOut);
    }

    // Uncovers the screen.
    public async Task RiseOut()
    {
        await MoveTo(_centerY - _panel.Size.Y, RISE_OUT_TIME, Tween.TransitionType.Cubic, Tween.EaseType.In);
        Visible = false;
    }

    private async Task MoveTo(float y, float time, Tween.TransitionType transition, Tween.EaseType ease)
    {
        Tween tween = CreateTween();
        tween.TweenProperty(_panel, "position:y", y, time)
            .SetTrans(transition)
            .SetEase(ease);
        await ToSignal(tween, Tween.SignalName.Finished);
    }
}
