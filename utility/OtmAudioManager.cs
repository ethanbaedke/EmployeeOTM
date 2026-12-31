using FMOD;
using FMOD.Studio;
using FmodGodot;
using Godot;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

public partial class OtmAudioManager : Node2D
{
    public static OtmAudioManager Instance { get; private set; } = null;

    public enum SoundEffect
    {
        Collision,
        Jump,
        CustomizationSelect,
        CustomizationScroll,
        MinigameScroll,
        MinigameSelect,
        // Typing and deleting characters in a text box. Both use the mini-game select sound.
        Typing,
        TypingDelete,
        Splash,
        Shackle,
        Gasp,
        Rise,
        Shine,
        Impact,
        GoodDing,
        BadDing,
        TvIn,
        TvOut,
        CoffeePour,
        CoffeeDeliver,
        MouseClick,
        Cheer,
    }

    public readonly record struct SoundEffectProperties(
        float PitchScale = 1.0f,
        // Linear volume: 0 is silent, 1 is the sound's default level.
        float Volume = 1.0f,
        // When false, the effect plays every time it's requested, even within SoundEffectRepeatThreshold.
        bool UseRepeatThreshold = true
    );

    // If the same sound effect is triggered again within this many seconds, the repeat is skipped.
    private const float SoundEffectRepeatThreshold = 0.1f;
    private const int MaxSimultaneousSoundEffects = 32;
    // Sounds that rise in pitch each time they play in a sequence. See GetRisingPitch.
    private const float RisingPitchStart = 0.75f;
    private const float RisingPitchStepSemitones = 2.0f;

    private static readonly AudioStreamWav CollisionSound = GD.Load<AudioStreamWav>("res://sfx/collision.wav");
    private static readonly AudioStreamWav JumpSound = GD.Load<AudioStreamWav>("res://sfx/jump.wav");
    private static readonly AudioStreamWav CustomizationSelect = GD.Load<AudioStreamWav>("res://sfx/customization_select.wav");
    private static readonly AudioStreamWav CustomizationScroll = GD.Load<AudioStreamWav>("res://sfx/customization_scroll.wav");
    private static readonly AudioStreamWav MinigameSelect = GD.Load<AudioStreamWav>("res://sfx/minigame_select.wav");
    private static readonly AudioStreamWav SplashSound = GD.Load<AudioStreamWav>("res://sfx/splash.wav");
    private static readonly AudioStreamWav ShackleSound = GD.Load<AudioStreamWav>("res://sfx/shackle.wav");
    private static readonly AudioStreamWav GaspSound = GD.Load<AudioStreamWav>("res://sfx/gasp.wav");
    private static readonly AudioStreamWav RiseSound = GD.Load<AudioStreamWav>("res://sfx/rise.wav");
    private static readonly AudioStreamWav ShineSound = GD.Load<AudioStreamWav>("res://sfx/shine.wav");
    private static readonly AudioStreamWav ImpactSound = GD.Load<AudioStreamWav>("res://sfx/impact.wav");
    private static readonly AudioStreamWav GoodDingSound = GD.Load<AudioStreamWav>("res://sfx/good_ding.wav");
    private static readonly AudioStreamWav BadDingSound = GD.Load<AudioStreamWav>("res://sfx/bad_ding.wav");
    private static readonly AudioStreamWav TvInSound = GD.Load<AudioStreamWav>("res://sfx/tv_in.wav");
    private static readonly AudioStreamWav TvOutSound = GD.Load<AudioStreamWav>("res://sfx/tv_out.wav");
    private static readonly AudioStreamWav CoffeePourSound = GD.Load<AudioStreamWav>("res://sfx/coffee_pour.wav");
    private static readonly AudioStreamWav CoffeeDeliverSound = GD.Load<AudioStreamWav>("res://sfx/coffee_received.wav");
    private static readonly AudioStreamWav MouseClickSound = GD.Load<AudioStreamWav>("res://sfx/mouse_click.wav");
    private static readonly AudioStreamWav CheerSound = GD.Load<AudioStreamWav>("res://sfx/cheer.wav");

    // Non-positional player, so sound effects play at full volume regardless of distance.
    private AudioStreamPlayer _soundEffectPlayer;
    private AudioStreamPlaybackPolyphonic _soundEffectPlayback;
    private readonly Dictionary<SoundEffect, ulong> _lastSoundEffectPlayTimesMsec = new Dictionary<SoundEffect, ulong>();

    public readonly record struct MusicCallbackData(
        EVENT_CALLBACK_TYPE Type,
        string MarkerName = null,
        int MarkerPosition = 0,
        int BeatBar = 0,
        int BeatBeat = 0,
        int BeatPosition = 0,
        float BeatTempo = 0.0f,
        int BeatTimeSignatureUpper = 0,
        int BeatTimeSignatureLower = 0
    );
    private readonly ConcurrentQueue<MusicCallbackData> _musicCallbackQueue = new ConcurrentQueue<MusicCallbackData>();

    public delegate void GameMusicCallbackDelegate(MusicCallbackData data);
    public GameMusicCallbackDelegate GameMusicCallback;

    [Signal]
    private delegate void MiniGameCountdownEndEventHandler();

    [Export(PropertyHint.None, "FmodEvent")]
    private Vector4I _gameMusicEvent;
    public EventInstance GameMusicInstance;
    // Must store callback delegate in field to prevent garbage collection.
    private EVENT_CALLBACK _gameMusicInstanceCallback;

    // While true, every sound effect is dropped. Used to silence the attract screen's background mini-games.
    public bool SoundEffectsMuted { get; set; } = false;

    // Menus and the screen transition pass ignoreMute, since they're used on the attract screen while its background mini-games are muted.
    // The effect's own pitch is multiplied by pitchMultiplier.
    public void PlaySoundEffect(SoundEffect soundEffect, bool ignoreMute = false, float pitchMultiplier = 1.0f)
    {
        if (SoundEffectsMuted && ignoreMute == false)
        {
            return;
        }

        SoundEffectProperties properties = GetSoundEffectProperties(soundEffect);

        // Real time, so the threshold is unaffected by Engine.TimeScale.
        ulong nowMsec = Time.GetTicksMsec();
        if (properties.UseRepeatThreshold
            && _lastSoundEffectPlayTimesMsec.TryGetValue(soundEffect, out ulong lastPlayMsec)
            && nowMsec - lastPlayMsec < (ulong)(SoundEffectRepeatThreshold * 1000.0f))
        {
            return;
        }

        AudioStreamWav stream = GetSoundEffectStream(soundEffect);
        if (stream == null)
        {
            OTMLogger.Instance.Error(this, $"No audio stream found for sound effect {soundEffect}.");
            return;
        }

        float volume = Mathf.Clamp(properties.Volume, 0.0f, 1.0f);
        if (volume <= 0.0f)
        {
            // Silent, so don't use up a playback slot.
            return;
        }

        float volumeDb = Mathf.LinearToDb(volume);
        long streamId = _soundEffectPlayback.PlayStream(stream, volumeDb: volumeDb, pitchScale: properties.PitchScale * pitchMultiplier);
        if (streamId == AudioStreamPlaybackPolyphonic.InvalidId)
        {
            OTMLogger.Instance.Warn(this, $"Could not play sound effect {soundEffect}: too many sound effects playing.");
            return;
        }

        _lastSoundEffectPlayTimesMsec[soundEffect] = nowMsec;
    }

    // The pitch multiplier for one sound in a rising sequence, such as stars being awarded one after another.
    // The first (index 0) is low, and each one after it is RisingPitchStepSemitones higher.
    public static float GetRisingPitch(int index)
    {
        return RisingPitchStart * Mathf.Pow(2.0f, index * RisingPitchStepSemitones / 12.0f);
    }

    public AudioStreamWav GetSoundEffectStream(SoundEffect soundEffect)
    {
        return soundEffect switch
        {
            SoundEffect.Collision => CollisionSound,
            SoundEffect.Jump => JumpSound,
            SoundEffect.CustomizationSelect => CustomizationSelect,
            SoundEffect.CustomizationScroll => CustomizationScroll,
            SoundEffect.MinigameScroll => MinigameSelect,
            SoundEffect.MinigameSelect => MinigameSelect,
            SoundEffect.Typing => MinigameSelect,
            SoundEffect.TypingDelete => MinigameSelect,
            SoundEffect.Splash => SplashSound,
            SoundEffect.Shackle => ShackleSound,
            SoundEffect.Gasp => GaspSound,
            SoundEffect.Rise => RiseSound,
            SoundEffect.Shine => ShineSound,
            SoundEffect.Impact => ImpactSound,
            SoundEffect.GoodDing => GoodDingSound,
            SoundEffect.BadDing => BadDingSound,
            SoundEffect.TvIn => TvInSound,
            SoundEffect.TvOut => TvOutSound,
            SoundEffect.CoffeePour => CoffeePourSound,
            SoundEffect.CoffeeDeliver => CoffeeDeliverSound,
            SoundEffect.MouseClick => MouseClickSound,
            SoundEffect.Cheer => CheerSound,
            _ => null,
        };
    }

    // Built on every call, so an effect can return randomized values (for example, a random pitch per play).
    public SoundEffectProperties GetSoundEffectProperties(SoundEffect soundEffect)
    {
        return soundEffect switch
        {
            SoundEffect.Collision => new SoundEffectProperties(PitchScale: (float)GD.RandRange(0.8, 1.2), Volume: 0.5f),
            SoundEffect.Jump => new SoundEffectProperties(PitchScale: (float)GD.RandRange(0.8, 1.2), Volume: 0.25f),
            SoundEffect.CustomizationSelect => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.5f),
            SoundEffect.CustomizationScroll => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.5f),
            SoundEffect.MinigameScroll => new SoundEffectProperties(PitchScale: 0.8f, Volume: 0.5f, UseRepeatThreshold: false),
            SoundEffect.MinigameSelect => new SoundEffectProperties(PitchScale: 1.2f, Volume: 0.5f),
            // Every key gets a sound, however fast they're typed.
            SoundEffect.Typing => new SoundEffectProperties(PitchScale: 1.2f, Volume: 0.5f, UseRepeatThreshold: false),
            SoundEffect.TypingDelete => new SoundEffectProperties(PitchScale: 0.9f, Volume: 0.5f, UseRepeatThreshold: false),
            SoundEffect.Splash => new SoundEffectProperties(PitchScale: (float)GD.RandRange(0.9, 1.1), Volume: 0.5f),
            SoundEffect.Shackle => new SoundEffectProperties(PitchScale: (float)GD.RandRange(0.9, 1.1), Volume: 0.5f),
            SoundEffect.Gasp => new SoundEffectProperties(PitchScale: (float)GD.RandRange(0.9, 1.1), Volume: 0.5f),
            SoundEffect.Rise => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.5f),
            SoundEffect.Shine => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.5f),
            SoundEffect.Impact => new SoundEffectProperties(PitchScale: 1.0f, Volume: 1.0f),
            SoundEffect.GoodDing => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.5f),
            SoundEffect.BadDing => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.5f),
            SoundEffect.TvIn => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.25f),
            SoundEffect.TvOut => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.25f),
            SoundEffect.CoffeePour => new SoundEffectProperties(PitchScale: (float)GD.RandRange(0.9, 1.1), Volume: 1.0f),
            SoundEffect.CoffeeDeliver => new SoundEffectProperties(PitchScale: (float)GD.RandRange(0.9, 1.1), Volume: 0.65f),
            SoundEffect.MouseClick => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.5f),
            SoundEffect.Cheer => new SoundEffectProperties(PitchScale: 1.0f, Volume: 0.5f),
            _ => new SoundEffectProperties(),
        };
    }

    // Lets the music continue from the lobby loop into the buildup used by matches.
    public void LeaveLobbyMusic()
    {
        GameMusicInstance.setParameterByName("LobbyLoopEnabled", 0.0f);
    }

    // Keeps the music in the lobby loop after all, if it hasn't moved on yet.
    public void StayInLobbyMusic()
    {
        GameMusicInstance.setParameterByName("LobbyLoopEnabled", 1.0f);
    }

    // Puts every mini-game music parameter back to rest and starts the music over from the lobby loop.
    // For leaving a match partway through, when the mini-game didn't get to clean up after itself.
    public void ResetMusicToLobby()
    {
        GameMusicInstance.setPaused(false);
        foreach (string parameter in new[] { "MiniGameInProgress", "SuddenDeathActive", "BallInPlay", "RecessOver", "FloodInProgress" })
        {
            GameMusicInstance.setParameterByName(parameter, 0.0f);
        }
        RestartLobbyMusic();
    }

    // Starts the music over from the lobby loop, as it was when the game launched.
    public void RestartLobbyMusic()
    {
        GameMusicInstance.setParameterByName("LobbyLoopEnabled", 1.0f);
        GameMusicInstance.setParameterByName("BuildupIndex", 0.0f);
        GameMusicInstance.start();
    }

    public float GetBeatTime()
    {
        return (120.0f / 130.0f) * 0.5f;
    }

    public async Task WaitForMiniGameCountdownFinished()
    {
        await ToSignal(this, SignalName.MiniGameCountdownEnd);
    }

    // Seconds until the music can leave the mini-game selection loop for a mini-game's countdown.
    // With skipNextJump, the time until the chance after the next one.
    public float TimeUntilMiniGameCountdownStart(bool skipNextJump = false)
    {
        return TimeUntilLoopJump(25857, 31383, 33220, skipNextJump);
    }

    // Seconds until the music can leave the results loop for sudden death's countdown.
    // With skipNextJump, the time until the chance after the next one.
    public float TimeUntilSuddenDeathCountdownStart(bool skipNextJump = false)
    {
        return TimeUntilLoopJump(18462, 24000, 25846, skipNextJump);
    }

    // Seconds until the music reaches the point it can jump out of a loop from. Positions are in milliseconds on the
    // music's timeline, and must match the FMOD project.
    private float TimeUntilLoopJump(int loopStart, int jump, int loopEnd, bool skipNextJump)
    {
        int timelinePos = 0;
        GameMusicInstance.getTimelinePosition(out timelinePos);

        if (timelinePos < jump && skipNextJump == false)
        {
            OTMLogger.Instance.Info(this, "No Skip: " + timelinePos.ToString() + " : " + (jump - timelinePos).ToString());
            return (jump - timelinePos) / 1000.0f;
        }
        else
        {
            OTMLogger.Instance.Info(this, "Skip: " + timelinePos.ToString() + " : " + ((loopEnd - timelinePos) + (jump - loopStart)).ToString());
            return ((loopEnd - timelinePos) + (jump - loopStart)) / 1000.0f;
        }
    }
    private RESULT OnGameMusicInstanceCallback(EVENT_CALLBACK_TYPE type, IntPtr evnt, IntPtr parameters)
    {
        // In the future, other callback types can be added to this switch statement.
        // The MusicCallbackData record will need to be updated with any relevant values to other callback types.
        switch (type)
        {
            case EVENT_CALLBACK_TYPE.TIMELINE_MARKER:
                TIMELINE_MARKER_PROPERTIES markerProperties = Marshal.PtrToStructure<TIMELINE_MARKER_PROPERTIES>(parameters);
                _musicCallbackQueue.Enqueue(new MusicCallbackData(
                    type,
                    MarkerName: markerProperties.name,
                    MarkerPosition: markerProperties.position
                ));
                break;
            case EVENT_CALLBACK_TYPE.TIMELINE_BEAT:
                TIMELINE_BEAT_PROPERTIES beatProperties = Marshal.PtrToStructure<TIMELINE_BEAT_PROPERTIES>(parameters);
                _musicCallbackQueue.Enqueue(new MusicCallbackData(
                    type,
                    BeatBar: beatProperties.bar,
                    BeatBeat: beatProperties.beat,
                    BeatPosition: beatProperties.position,
                    BeatTempo: beatProperties.tempo,
                    BeatTimeSignatureUpper: beatProperties.timesignatureupper,
                    BeatTimeSignatureLower: beatProperties.timesignaturelower
                ));
                break;
            default:
                _musicCallbackQueue.Enqueue(new MusicCallbackData(
                    type
                ));
                break;
        }
        return default;
    }

    public override void _Ready()
    {
        base._Ready();
        Instance = this;

        FmodAudioServer.GetEventDescription(_gameMusicEvent).createInstance(out GameMusicInstance);
        _gameMusicInstanceCallback = OnGameMusicInstanceCallback;
        GameMusicInstance.setCallback(_gameMusicInstanceCallback);
        GameMusicInstance.start();

        _soundEffectPlayer = new AudioStreamPlayer();
        // Keeps playing while the game is paused, so the pause menu has sound.
        _soundEffectPlayer.ProcessMode = ProcessModeEnum.Always;
        _soundEffectPlayer.Stream = new AudioStreamPolyphonic { Polyphony = MaxSimultaneousSoundEffects };
        AddChild(_soundEffectPlayer);
        _soundEffectPlayer.Play();
        _soundEffectPlayback = (AudioStreamPlaybackPolyphonic)_soundEffectPlayer.GetStreamPlayback();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        while (_musicCallbackQueue.TryDequeue(out MusicCallbackData data))
        {
            GameMusicCallback?.Invoke(data);
        }
    }
}
