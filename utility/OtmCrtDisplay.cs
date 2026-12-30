using Godot;

// Draws the whole screen, including the desktop around the game, as if it were on a curved CRT.
// Sits on the topmost canvas layer and redraws everything beneath it through effects/crt_display.gdshader.
public partial class OtmCrtDisplay : CanvasLayer
{
	public static OtmCrtDisplay Instance { get; private set; } = null;

	public bool Enabled
	{
		get => Visible;
		set => Visible = value;
	}

	public override void _Ready()
	{
		base._Ready();
		Instance = this;
	}

	public override void _Input(InputEvent @event)
	{
		base._Input(@event);

		if (OS.IsDebugBuild() == false || @event.IsPressed() == false || @event.IsEcho())
		{
			return;
		}

		if (@event is InputEventKey keyEvent && keyEvent.Keycode == Key.F9)
		{
			Enabled = !Enabled;
			OTMLogger.Instance.Debug(this, $"CRT display {(Enabled ? "enabled" : "disabled")}.");
		}
	}
}
