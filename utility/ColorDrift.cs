using Godot;

// Slowly drifts the colours of the whole picture during mini-games. See effects/color_drift.gdshader.
// The material's wall_amount sets how much the office wall takes part.
// Starts at nothing and builds linearly to full strength at the average game time, speeding up as it goes.
// Runs in real time, so slow motion doesn't affect it.
// Sits beneath the beat breathing and CRT display. F7 toggles it in debug builds.
public partial class ColorDrift : CanvasLayer
{
	public static ColorDrift Instance { get; private set; } = null;

	[Export] private ColorRect _rect;

	// How far colours sway to either side of their own hue at full strength, in degrees. High values make players hard to
	// tell apart by colour.
	[Export(PropertyHint.Range, "0,180,1")] private float _hueSway = 9.0f;

	// Saturation at full strength. 1 leaves it as it is.
	[Export(PropertyHint.Range, "0,3,0.05")] private float _saturation = 1.5f;

	// How strongly platforms, furniture and the wall are tinted at full strength.
	[Export(PropertyHint.Range, "0,0.5,0.01")] private float _tint = 0.14f;

	// Full trips through every tint per second, at the start of a mini-game and at its average game time.
	// The hue sways back and forth at the same rate.
	[Export(PropertyHint.Range, "0,1,0.01")] private float _startSpeed = 0.08f;
	[Export(PropertyHint.Range, "0,1,0.01")] private float _endSpeed = 0.2f;

	// Set while a mini-game is on screen. Stops at once when turned off, so only do that while the screen is covered.
	public bool Active { get; set; } = false;

	// The background colour that drifts by wall_amount instead of fully. Null uses the office wall's, from the shader.
	// Set it back to null when done.
	public Color? WallColorOverride
	{
		set => _material.SetShaderParameter("wall_color", value.HasValue ? value.Value : default(Variant));
	}

	private bool _enabled = true;
	private ShaderMaterial _material;
	private float _strength = 0.0f;
	private float _phase = 0.0f;

	public override void _Ready()
	{
		base._Ready();
		Instance = this;
		_material = (ShaderMaterial)_rect.Material;
		Visible = false;
		_phase = GD.Randf();
	}

	public override void _Process(double delta)
	{
		base._Process(delta);

		float realDelta = (float)(delta / Mathf.Max(Engine.TimeScale, 0.001));
		_strength = Active ? OtmScreenEffects.Instance.MiniGameProgress : 0.0f;
		Visible = _enabled && _strength > 0.0f;

		// Advanced by speed each frame, so changing the speed never makes the colours jump.
		_phase += Mathf.Lerp(_startSpeed, _endSpeed, _strength) * realDelta;

		_material.SetShaderParameter("strength", _strength);
		_material.SetShaderParameter("hue_shift", Mathf.DegToRad(_hueSway) * Mathf.Sin(_phase * Mathf.Tau));
		_material.SetShaderParameter("saturation", _saturation);
		_material.SetShaderParameter("tint_amount", _tint);
		_material.SetShaderParameter("tint_phase", _phase);
	}

	public override void _Input(InputEvent @event)
	{
		base._Input(@event);

		if (OS.IsDebugBuild() == false || @event.IsPressed() == false || @event.IsEcho())
		{
			return;
		}

		if (@event is InputEventKey keyEvent && keyEvent.Keycode == Key.F7)
		{
			_enabled = !_enabled;
			OTMLogger.Instance.Debug(this, $"Color drift {(_enabled ? "enabled" : "disabled")}.");
		}
	}
}
