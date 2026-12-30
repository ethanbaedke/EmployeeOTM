using FMOD.Studio;
using FmodGodot;
using Godot;
using System.Collections.Generic;

// Makes the whole picture swell on the beats of the game music and settle in between, during mini-games.
// These pulses are small, and grow as the mini-game goes on. The big pulses are saved for on-screen countdowns, on each
// beat where new text appears.
//
// Each swell has to start before its beat so that its peak lands on it, so beats are predicted rather than reacted to:
// the time of a beat is worked out from the music's playback position, and the rest follow from the tempo.
//
// Sits just beneath the CRT display, so the picture breathes while the screen it is shown on stays still.
// F11 toggles it in debug builds.
public partial class BeatBreathing : CanvasLayer
{
	// The beat estimate moves this share of the way to each new reading per second, which smooths out FMOD's uneven updates.
	private const float CorrectionPerSecond = 4.0f;
	// If the estimate is off by more than this share of a beat, the music has jumped, so it is corrected at once.
	private const float MaxSmoothedError = 0.2f;

	public static BeatBreathing Instance { get; private set; } = null;

	[Export] private ColorRect _rect;

	// How far the picture zooms in on every beat, at the start of a mini-game and at its average game time. 0.05 is 5%.
	[Export(PropertyHint.Range, "0,0.15,0.001")] private float _startSwell = 0.004f;
	[Export(PropertyHint.Range, "0,0.15,0.001")] private float _endSwell = 0.008f;

	// How far the picture zooms in when countdown text appears.
	[Export(PropertyHint.Range, "0,0.15,0.001")] private float _countdownSwell = 0.04f;

	// How long before the beat the swell starts, in seconds. Lower is punchier. It settles over the rest of the beat.
	[Export(PropertyHint.Range, "0.01,0.3,0.01")] private float _swellTime = 0.07f;

	// Moves the peak relative to the beat, in seconds. Raise it if pulses look early, lower it if they look late.
	[Export(PropertyHint.Range, "-0.2,0.2,0.005")] private float _peakOffset = 0.0f;

	private bool _enabled = true;
	private bool _pulsing = false;
	private ShaderMaterial _material;

	// Times are in unpaused real seconds. Slow motion is ignored because it doesn't slow the music, and paused time is
	// left out because the music is paused too.
	private double _beatTime;
	private bool _hasBeat = false;
	private double _beatLength;
	private double _outputDelay;

	// The last beat FMOD reported.
	private int _reportedPositionMsec;

	// When the current countdown's first beat is heard, and which beats after it (0 being the first) show new text.
	private double _countdownFirstBeat = 0.0;
	private readonly HashSet<int> _countdownTextBeats = new HashSet<int>();

	// The beat the current swell belongs to, and how strong it is.
	private double _pulseBeatTime = double.NegativeInfinity;
	private float _pulseSwell = 0.0f;

	private static double Now => OtmPauseMenu.UnpausedTicksMsec / 1000.0;

	// Pulses on every beat until StopPulsing.
	public void StartPulsing()
	{
		_pulsing = true;
	}

	// Also cancels any countdown. Stops at once, even partway through a swell, so only call it while the screen is covered.
	public void StopPulsing()
	{
		_pulsing = false;
		_pulseSwell = 0.0f;
		_countdownTextBeats.Clear();
	}

	// Call on the first beat of an on-screen countdown, with how many beats each piece of text is shown for.
	// Gives a big pulse on the beat where each one appears, even if StartPulsing hasn't been called.
	public void StartCountdown(int[] beatsPerText)
	{
		_countdownFirstBeat = Now + _outputDelay;
		_countdownTextBeats.Clear();
		int beat = 0;
		foreach (int beats in beatsPerText)
		{
			_countdownTextBeats.Add(beat);
			beat += beats;
		}
	}

	public override void _Ready()
	{
		base._Ready();
		Instance = this;
		_material = (ShaderMaterial)_rect.Material;
		Visible = false;
		OtmAudioManager.Instance.GameMusicCallback += OnGameMusicCallback;

		// Playback runs ahead of what is heard by this much, according to FMOD's documentation.
		FmodAudioServer.Core.getDSPBufferSize(out uint bufferLength, out int bufferCount);
		FmodAudioServer.Core.getSoftwareFormat(out int sampleRate, out _, out _);
		_outputDelay = sampleRate > 0 ? bufferLength * (bufferCount - 1.5) / sampleRate : 0.0;
	}

	// _Ready only runs the first time, but this leaves and re-enters the tree when it's moved into the game's viewport.
	public override void _EnterTree()
	{
		base._EnterTree();
		if (IsNodeReady())
		{
			OtmAudioManager.Instance.GameMusicCallback += OnGameMusicCallback;
		}
	}

	public override void _ExitTree()
	{
		base._ExitTree();
		OtmAudioManager.Instance.GameMusicCallback -= OnGameMusicCallback;
	}

	public override void _Process(double delta)
	{
		base._Process(delta);

		float swell = 0.0f;
		if (_hasBeat)
		{
			UpdateBeatTime(delta / Mathf.Max(Engine.TimeScale, 0.001));
			swell = GetSwell();
		}

		_material.SetShaderParameter("swell", swell);
		Visible = _enabled && swell > 0.0f;
	}

	public override void _Input(InputEvent @event)
	{
		base._Input(@event);

		if (OS.IsDebugBuild() == false || @event.IsPressed() == false || @event.IsEcho())
		{
			return;
		}

		if (@event is InputEventKey keyEvent && keyEvent.Keycode == Key.F11)
		{
			_enabled = !_enabled;
			OTMLogger.Instance.Debug(this, $"Beat breathing {(_enabled ? "enabled" : "disabled")}.");
		}
	}

	private void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
	{
		if (data.Type != EVENT_CALLBACK_TYPE.TIMELINE_BEAT || data.BeatTempo <= 0.0f)
		{
			return;
		}

		_beatLength = 60.0 / data.BeatTempo;
		_reportedPositionMsec = data.BeatPosition;

		if (_hasBeat == false)
		{
			_hasBeat = true;
			_beatTime = Now + _outputDelay;
		}
	}

	// Keeps _beatTime at the time a recent beat is heard.
	private void UpdateBeatTime(double realDelta)
	{
		OtmAudioManager.Instance.GameMusicInstance.getTimelinePosition(out int positionMsec);
		double sinceBeat = Mathf.PosMod((positionMsec - _reportedPositionMsec) / 1000.0, _beatLength);
		double measured = Now - sinceBeat + _outputDelay;

		// Compare with the closest beat, whichever one that is.
		double beatsApart = Mathf.Round((measured - _beatTime) / _beatLength);
		_beatTime += beatsApart * _beatLength;
		double error = measured - _beatTime;
		bool jumped = Mathf.Abs(error) > MaxSmoothedError * _beatLength;
		_beatTime += jumped ? error : error * Mathf.Min(CorrectionPerSecond * realDelta, 1.0);
	}

	private float GetSwell()
	{
		// Each swell runs from _swellTime before its beat until the next one starts.
		double swellTime = Mathf.Min(_swellTime, _beatLength * 0.9);
		double now = Now - _peakOffset;
		double beat = _beatTime + Mathf.Floor((now + swellTime - _beatTime) / _beatLength) * _beatLength;

		if (Mathf.Abs(beat - _pulseBeatTime) > _beatLength * 0.5)
		{
			_pulseSwell = GetBeatSwell(beat);
		}
		else if (ShowsCountdownText(beat))
		{
			// A countdown is only announced on its first beat, when that beat's swell has already begun.
			_pulseSwell = _countdownSwell;
		}
		_pulseBeatTime = beat;

		double time = now - beat;
		if (time < 0.0)
		{
			return _pulseSwell * Mathf.SmoothStep(0.0f, 1.0f, (float)(1.0 + time / swellTime));
		}

		float remaining = Mathf.Clamp((float)(1.0 - time / (_beatLength - swellTime)), 0.0f, 1.0f);
		return _pulseSwell * remaining * remaining;
	}

	private bool ShowsCountdownText(double beat)
	{
		return _countdownTextBeats.Contains(Mathf.RoundToInt((beat - _countdownFirstBeat) / _beatLength));
	}

	private float GetBeatSwell(double beat)
	{
		if (ShowsCountdownText(beat))
		{
			return _countdownSwell;
		}
		return _pulsing ? Mathf.Lerp(_startSwell, _endSwell, OtmScreenEffects.Instance.MiniGameProgress) : 0.0f;
	}
}
