using System.Collections.Generic;
using Godot;

// Makes the picture ripple like liquid during mini-games, and sends shockwaves through it when players collide.
// The ripples start at nothing and build linearly to full size at the average game time. Shockwaves are always full size.
// Runs in real time, so slow motion doesn't affect it. See effects/liquid_warp.gdshader.
// Sits beneath the beat breathing and CRT display. F6 toggles it in debug builds.
public partial class LiquidWarp : CanvasLayer
{
	private struct Shockwave
	{
		// Where in the level it started, so that it stays put when the camera moves.
		public Vector2 Position;
		public float Age;
	}

	// Must match the shader.
	private const int MaxShockwaves = 8;
	// The height that sizes in pixels are measured against.
	private const float ReferenceHeight = 1080.0f;
	// Shockwaves this close together, in seconds and pixels, count as one, since both players in a collision send one.
	private const float MergeTime = 0.1f;
	private const float MergeDistance = 150.0f;

	public static LiquidWarp Instance { get; private set; } = null;

	[Export] private ColorRect _rect;

	// How far ripples move the picture at full strength, in pixels. High values make jumps harder to judge.
	[Export(PropertyHint.Range, "0,40,0.5")] private float _ripplePixels = 8.0f;

	// How fast the ripples roll, at the start of a mini-game and at its average game time.
	[Export(PropertyHint.Range, "0,10,0.1")] private float _startRippleSpeed = 1.0f;
	[Export(PropertyHint.Range, "0,10,0.1")] private float _endRippleSpeed = 2.5f;

	// How far a shockwave pushes the picture as it starts, in pixels.
	[Export(PropertyHint.Range, "0,100,0.5")] private float _shockwavePixels = 6.0f;

	// How fast shockwaves spread, in screen heights per second.
	[Export(PropertyHint.Range, "0.1,5,0.1")] private float _shockwaveSpeed = 1.4f;

	// Seconds until a shockwave has faded away.
	[Export(PropertyHint.Range, "0.1,3,0.05")] private float _shockwaveTime = 0.8f;

	// Set while a mini-game is on screen. Stops at once when turned off, so only do that while the screen is covered.
	public bool Active { get; set; } = false;

	private readonly List<Shockwave> _shockwaves = new List<Shockwave>();
	private readonly Vector4[] _shockwaveParameters = new Vector4[MaxShockwaves];
	private bool _enabled = true;
	private ShaderMaterial _material;
	private float _ripplePhase = 0.0f;

	// Sends a shockwave out from where the source is now.
	// Ignored outside mini-games, which covers the lobby and the attract screen's background footage.
	public void AddShockwave(Node2D source)
	{
		if (Active == false)
		{
			return;
		}

		Vector2 position = source.GlobalPosition;
		for (int i = 0; i < _shockwaves.Count; i++)
		{
			if (_shockwaves[i].Age < MergeTime && _shockwaves[i].Position.DistanceTo(position) < MergeDistance)
			{
				return;
			}
		}

		if (_shockwaves.Count == MaxShockwaves)
		{
			// The oldest is the most faded.
			_shockwaves.RemoveAt(0);
		}
		_shockwaves.Add(new Shockwave { Position = position, Age = 0.0f });
	}

	public override void _Ready()
	{
		base._Ready();
		Instance = this;
		_material = (ShaderMaterial)_rect.Material;
		Visible = false;
	}

	public override void _Process(double delta)
	{
		base._Process(delta);

		if (Active == false)
		{
			_shockwaves.Clear();
			Visible = false;
			return;
		}

		float realDelta = (float)(delta / Mathf.Max(Engine.TimeScale, 0.001));
		float progress = OtmScreenEffects.Instance.MiniGameProgress;

		// Advanced by speed each frame, so changing the speed never makes the ripples jump.
		_ripplePhase += Mathf.Lerp(_startRippleSpeed, _endRippleSpeed, progress) * realDelta;
		_material.SetShaderParameter("ripple_size", _ripplePixels / ReferenceHeight * progress);
		_material.SetShaderParameter("ripple_phase", _ripplePhase);

		UpdateShockwaves(realDelta);
		Visible = _enabled && (progress > 0.0f || _shockwaves.Count > 0);
	}

	private void UpdateShockwaves(float realDelta)
	{
		float fullSize = _shockwavePixels / ReferenceHeight;
		for (int i = _shockwaves.Count - 1; i >= 0; i--)
		{
			Shockwave shockwave = _shockwaves[i];
			shockwave.Age += realDelta;
			_shockwaves[i] = shockwave;
			if (shockwave.Age >= _shockwaveTime)
			{
				_shockwaves.RemoveAt(i);
			}
		}

		Transform2D levelToScreen = GetViewport().CanvasTransform;
		float screenHeight = GetViewport().GetVisibleRect().Size.Y;
		for (int i = 0; i < _shockwaves.Count; i++)
		{
			Shockwave shockwave = _shockwaves[i];
			Vector2 centre = levelToScreen * shockwave.Position / screenHeight;
			float remaining = 1.0f - shockwave.Age / _shockwaveTime;
			_shockwaveParameters[i] = new Vector4(
				centre.X,
				centre.Y,
				shockwave.Age * _shockwaveSpeed,
				fullSize * remaining * remaining);
		}

		_material.SetShaderParameter("shockwaves", _shockwaveParameters);
		_material.SetShaderParameter("shockwave_count", _shockwaves.Count);
		_material.SetShaderParameter("full_shockwave_size", Mathf.Max(fullSize, 0.0001f));
	}

	public override void _Input(InputEvent @event)
	{
		base._Input(@event);

		if (OS.IsDebugBuild() == false || @event.IsPressed() == false || @event.IsEcho())
		{
			return;
		}

		if (@event is InputEventKey keyEvent && keyEvent.Keycode == Key.F6)
		{
			_enabled = !_enabled;
			OTMLogger.Instance.Debug(this, $"Liquid warp {(_enabled ? "enabled" : "disabled")}.");
		}
	}
}
