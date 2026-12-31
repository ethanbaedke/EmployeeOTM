using Godot;
using Godot.Collections;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class UnhingedCoworker : MiniGame, INameProvider
{
    // Where the coworker's swearing comes from, relative to them.
    private const float SWEAR_EFFECT_OFFSET_Y = -110.0f;
    // Seconds between idle swear words. Faster than the default, since swearing is the coworker's whole thing.
    private const float SWEAR_TRICKLE_INTERVAL = 0.5f;
    // Beats the joke recipient takes to fade in when it appears and fade out when it takes a joke.
    private const float HR_FADE_BEATS = 0.5f;
    // Seconds the recipient stays after taking a joke before it fades out.
    private const float HR_FADE_OUT_DELAY = 1.0f;
    // Where the warning appears over a recipient who took a joke, relative to them, and how long it takes to fade in.
    private static readonly Vector2 HR_WARNING_OFFSET = new Vector2(0.0f, -60.0f);
    private const float HR_WARNING_FADE_DURATION = 0.15f;
    // How fast the joke teller runs compared to everyone else.
    private const float JOKE_TELLER_SPEED_FACTOR = 1.1f;

    [Export]
    private Node2D[] _hrSpawnPoints;

    private PackedScene _funnyJokeScene = GD.Load<PackedScene>("res://entities/funny_joke.tscn");
    private PackedScene _hrScene = GD.Load<PackedScene>("res://entities/hr_joke_recipient.tscn");
    private PackedScene _jokeWarningScene = GD.Load<PackedScene>("res://entities/joke_warning.tscn");
    private HeldItemRecipient _hr = null;
    private Scientist _jokeTeller = null;
    private Scientist[] _jokeStoppers = null;
    private Array<Node2D> _remainingHrSpawnPoints;
    private SwearEffect _swearEffect = null;

    public void SpawnHR()
    {
        if (_remainingHrSpawnPoints == null || _remainingHrSpawnPoints.Count == 0)
        {
            _remainingHrSpawnPoints = new Array<Node2D>(_hrSpawnPoints);
        }
        Node2D spawnPoint = _remainingHrSpawnPoints.PickRandom();
        _remainingHrSpawnPoints.Remove(spawnPoint);

        _hr = _hrScene.Instantiate<HeldItemRecipient>();
        this.AddChild(_hr);
        _hr.GlobalPosition = spawnPoint.GlobalPosition;
        _hr.HeldItemRecieved += OnJokeRecieved;

        // Fade in.
        _hr.Modulate = Colors.Transparent;
        Tween fadeInTween = _hr.CreateTween();
        fadeInTween.TweenProperty(_hr, "modulate", Colors.White, OtmAudioManager.Instance.GetBeatTime() * HR_FADE_BEATS);
    }

    // Stops the recipient taking jokes, fades it out, then frees it.
    private void RemoveHR(HeldItemRecipient hr)
    {
        hr.HeldItemRecieved -= OnJokeRecieved;
        // Deferred, since this is called from the recipient's collision callback.
        hr.SetDeferred(Area2D.PropertyName.Monitoring, false);

        Tween fadeOutTween = hr.CreateTween();
        // Hold first, so the joke can be seen landing on the recipient.
        fadeOutTween.TweenInterval(HR_FADE_OUT_DELAY);
        fadeOutTween.TweenProperty(hr, "modulate", Colors.Transparent, OtmAudioManager.Instance.GetBeatTime() * HR_FADE_BEATS);
        fadeOutTween.TweenCallback(Callable.From(hr.QueueFree));
    }

    private void OnJokeRecieved(Scientist deliverer)
    {
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Gasp);

        // The coworker swears up a storm as they deliver the joke.
        if (IsInstanceValid(_swearEffect))
        {
            _swearEffect.Burst();
        }

        ShowWarning(_hr);

        deliverer.HeldEmployeeData.MiniGamePointTracker += 3;
        DisplayPointAwardEffect(deliverer, 3);
        RemoveHR(_hr);
        GiveJokeToTeller();
        SpawnHR();
    }

    // Puts a warning over the recipient who took the joke. It replaces their arrow, and goes away with them.
    private void ShowWarning(HeldItemRecipient hr)
    {
        Node2D warning = _jokeWarningScene.Instantiate<Node2D>();
        warning.Position = HR_WARNING_OFFSET;
        warning.Modulate = Colors.Transparent;
        // Deferred, since this is called from the recipient's collision callback.
        hr.CallDeferred(Node.MethodName.AddChild, warning);
        hr.CreateTween().TweenProperty(hr.GetNode("Arrow"), "modulate:a", 0.0f, HR_WARNING_FADE_DURATION);
        // Run by the recipient, since the warning isn't in the tree yet.
        hr.CreateTween().TweenProperty(warning, "modulate", Colors.White, HR_WARNING_FADE_DURATION);
    }

    private void AwardPoints()
    {
        foreach (Scientist scientist in _jokeStoppers)
        {
            scientist.HeldEmployeeData.MiniGamePointTracker += 1;
            DisplayPointAwardEffect(scientist, 1);
        }
    }

    private void GiveJokeToTeller()
    {
        HeldItem joke = _funnyJokeScene.Instantiate<HeldItem>();
        _jokeTeller.AddChild(joke);
    }

    // The employee with the fewest stars plays alone against the other three.
    protected override EmployeeData[] OrderEmployeesForSlots(EmployeeData[] employees)
    {
        return FewestStarsFirst(employees);
    }

    // The tutorial shows the real joke teller, even if they're a bot, then two of the people stopping them,
    // preferring real players.
    protected override EmployeeData[] GetFixedTutorialPlayers()
    {
        EmployeeData[] stoppers = new[] { _scientists[1], _scientists[2], _scientists[3] }
            .Select(scientist => scientist.HeldEmployeeData)
            .OrderByDescending(employee => IsRealPlayer(employee))
            .ToArray();
        return new EmployeeData[] { _scientists[0].HeldEmployeeData, stoppers[0], stoppers[1] };
    }

    // The joke teller against everyone stopping them, who all share a score.
    protected override int[][] GetTeams()
    {
        return new int[][] { new[] { 0 }, new[] { 1, 2, 3 } };
    }

    public static string OTMGetName()
    {
        return "Unhinged Coworker";
    }

    protected override void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        base.OnGameMusicCallback(data);

        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_BEAT)
        {
            if (_miniGameStarted && data.BeatBeat == 1)
            {
                AwardPoints();
            }
        }
    }

    public override async Task StartMiniGame()
    {
        await base.StartMiniGame();

        // The coworker mutters swears the whole game, and bursts when they deliver a joke.
        _swearEffect = new SwearEffect();
        _swearEffect.PlayBurstOnStart = false;
        _swearEffect.TrickleInterval = SWEAR_TRICKLE_INTERVAL;
        _swearEffect.Position = new Vector2(0.0f, SWEAR_EFFECT_OFFSET_Y);
        _jokeTeller.AddChild(_swearEffect);

        GiveJokeToTeller();
    }

    public override void _Ready()
    {
        base._Ready();

        SetGameMusicParameter("MiniGameIndex", 9.0f);

        _jokeTeller = _scientists[0];
        // Single out the joke teller, since everyone else is trying to stop them.
        _jokeTeller.SetSingledOut(true);
        // Bumping into the joke teller stuns whoever they hit, but never them.
        _jokeTeller.CanBeStunned = false;
        _jokeTeller.SpeedFactor = JOKE_TELLER_SPEED_FACTOR;
        _jokeStoppers = new Scientist[]
        {
            _scientists[1],
            _scientists[2],
            _scientists[3],
        };
        // Everyone stopping the joke teller can bump into each other without being stunned.
        foreach (Scientist scientist in _jokeStoppers)
        {
            scientist.StunTeam = 0;
        }

        // Here from the start, so everyone can see where the first joke is headed before the mini-game begins.
        SpawnHR();
    }
}
