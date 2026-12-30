using Godot;

// Visual effects that cover the whole game. OtmDesktop moves them into the game's viewport, so they don't touch the
// window around it or the CRT display.
// RGB split: the colour channels drift apart on noise. Its strength is a baseline that is always on, plus a boost that
// code can hold (RgbSplitBoost) or fire as a fading pulse (PulseRgbSplit). The larger boost wins.
public partial class OtmScreenEffects : CanvasLayer
{
	public static OtmScreenEffects Instance { get; private set; } = null;

	[Export] private ColorRect _rgbSplitRect;

	// Always-on strength. 1 moves each channel up to the shader's max_offset pixels.
	[Export] public float RgbSplitBaseline { get; set; } = 0.6f;

	// The shader's max_offset once a mini-game reaches its average game time. At the start of a mini-game, and outside
	// mini-games, the value set on the material is used.
	[Export] private float _rgbSplitMaxOffsetAtAverageGameTime = 12.0f;

	// Extra strength held until set back to 0.
	public float RgbSplitBoost { get; set; } = 0.0f;

	// How far the current mini-game is through its average game time, from 0 to 1. Set by MiniGame; 0 outside mini-games.
	// Blends max_offset from the material's value up to _rgbSplitMaxOffsetAtAverageGameTime.
	public float MiniGameProgress
	{
		get => _miniGameProgress;
		set
		{
			_miniGameProgress = Mathf.Clamp(value, 0.0f, 1.0f);
			float maxOffset = Mathf.Lerp(_defaultRgbSplitMaxOffset, _rgbSplitMaxOffsetAtAverageGameTime, _miniGameProgress);
			_rgbSplitMaterial.SetShaderParameter("max_offset", maxOffset);
		}
	}

	private ShaderMaterial _rgbSplitMaterial;
	private float _defaultRgbSplitMaxOffset;
	private float _miniGameProgress = 0.0f;
	private float _pulseAmount = 0.0f;
	private float _pulseDuration = 0.0f;
	private ulong _pulseStartMsec = 0;

	// Adds a boost of the given strength that fades to nothing over the duration, in real seconds
	// (unaffected by slow motion, and held while paused).
	public void PulseRgbSplit(float amount, float durationSeconds)
	{
		_pulseAmount = amount;
		_pulseDuration = Mathf.Max(durationSeconds, 0.001f);
		_pulseStartMsec = OtmPauseMenu.UnpausedTicksMsec;
	}

	public override void _Ready()
	{
		base._Ready();
		Instance = this;
		_rgbSplitMaterial = (ShaderMaterial)_rgbSplitRect.Material;

		Variant maxOffset = _rgbSplitMaterial.GetShaderParameter("max_offset");
		if (maxOffset.VariantType == Variant.Type.Nil)
		{
			maxOffset = RenderingServer.ShaderGetParameterDefault(_rgbSplitMaterial.Shader.GetRid(), "max_offset");
		}
		_defaultRgbSplitMaxOffset = (float)maxOffset;
	}

	public override void _Process(double delta)
	{
		base._Process(delta);

		float pulse = 0.0f;
		if (_pulseAmount > 0.0f)
		{
			float t = (OtmPauseMenu.UnpausedTicksMsec - _pulseStartMsec) / 1000.0f / _pulseDuration;
			if (t >= 1.0f)
			{
				_pulseAmount = 0.0f;
			}
			else
			{
				pulse = _pulseAmount * (1.0f - t) * (1.0f - t);
			}
		}

		float strength = RgbSplitBaseline + Mathf.Max(RgbSplitBoost, pulse);
		_rgbSplitMaterial.SetShaderParameter("strength", strength);
		_rgbSplitRect.Visible = strength > 0.0f;
	}

	public override void _Input(InputEvent @event)
	{
		base._Input(@event);

		if (OS.IsDebugBuild() == false || @event.IsPressed() == false || @event.IsEcho())
		{
			return;
		}

		if (@event is InputEventKey keyEvent && keyEvent.Keycode == Key.F10)
		{
			OTMLogger.Instance.Debug(this, "Pulsing RGB split.");
			PulseRgbSplit(2.0f, 1.5f);
		}
	}
}
