using Godot;
using Godot.Collections;
using System;
using System.Linq;
using System.Threading.Tasks;

public partial class SuddenDeath : Node2D
{
    [Signal]
    public delegate void GameFinishedEventHandler();

    [Export]
    private Node2D[] _spawnPoints = new Node2D[5];
    [Export]
    private Area2D _deathArea;
    [Export]
    private CenterScreenCountdown _centerScreenCountdown;
    [Export]
    private MiniGameTutorial _tutorial;
    [Export]
    private MiniGameCamera _camera;
    [Export]
    private Node _background;
    [Export(PropertyHint.MultilineText)]
    private string _description;
    // Shown looping in the tutorial panel before sudden death starts.
    [Export]
    private PackedScene _tutorialScene;

    // The fewest seconds the tutorial stays on screen. Longer than for mini-games, so there's always time to see the
    // player fall, which is at the end of the tutorial's 2.25 second loop. Must be well below the length of the music's
    // loop (7.4 seconds), since going around it again is what makes up the time.
    private const float MINIMUM_TUTORIAL_TIME = 4.0f;

    private PackedScene _scientistScene = GD.Load<PackedScene>("res://entities/scientist/scientist.tscn");
    private Array<Scientist> _participants = new Array<Scientist>();
    // Sudden death is over once only this many participants are left. They all win it.
    private int _survivorCount = 1;
    // Whether StartSuddenDeath has been called.
    private bool _started = false;

    public void InitializeSuddenDeath(MatchData matchData, Array<EmployeeData> participants, int survivorCount)
    {
        _survivorCount = survivorCount;

        // Spawn participants.
        switch (participants.Count)
        {
            case 2:
                SpawnParticipantAtPoint(matchData, participants[0], _spawnPoints[0].GlobalPosition);
                SpawnParticipantAtPoint(matchData, participants[1], _spawnPoints[4].GlobalPosition);
                break;
            case 3:
                SpawnParticipantAtPoint(matchData, participants[0], _spawnPoints[0].GlobalPosition);
                SpawnParticipantAtPoint(matchData, participants[1], _spawnPoints[2].GlobalPosition);
                SpawnParticipantAtPoint(matchData, participants[2], _spawnPoints[4].GlobalPosition);
                break;
            case 4:
                SpawnParticipantAtPoint(matchData, participants[0], _spawnPoints[0].GlobalPosition);
                SpawnParticipantAtPoint(matchData, participants[1], _spawnPoints[1].GlobalPosition);
                SpawnParticipantAtPoint(matchData, participants[2], _spawnPoints[3].GlobalPosition);
                SpawnParticipantAtPoint(matchData, participants[3], _spawnPoints[4].GlobalPosition);
                break;
        }

        // Disable all participants.
        foreach (Scientist participant in _participants)
        {
            participant.ProcessMode = ProcessModeEnum.Disabled;
        }

        // Normalize total points among participants.
        int minPoints = int.MaxValue;
        foreach (EmployeeData empData in participants)
        {
            minPoints = Mathf.Min(minPoints, empData.TotalPoints);
        }
        foreach (EmployeeData empData in participants)
        {
            empData.TotalPoints = minPoints;
        }
    }

    // This does not return when the tutorial ends, but rather as soon as it is ready for StartSuddenDeath to be called.
    // Must be called after InitializeSuddenDeath.
    public async Task PlayTutorial()
    {
        // The tutorial leaves a beat before the countdown starts.
        float beatTime = OtmAudioManager.Instance.GetBeatTime();
        float minimumTime = MINIMUM_TUTORIAL_TIME + beatTime;
        float returnWaitTime = 0.0f;
        float tutorialTime = OtmAudioManager.Instance.TimeUntilSuddenDeathCountdownStart();
        if (tutorialTime < minimumTime)
        {
            // Too soon to show the tutorial, so stay in the music's loop for another round.
            tutorialTime = OtmAudioManager.Instance.TimeUntilSuddenDeathCountdownStart(true);
            returnWaitTime = minimumTime;
        }

        // Take turns showing every real player in sudden death, or everyone in it when there are none.
        EmployeeData[] everyone = _participants.Select(participant => participant.HeldEmployeeData).ToArray();
        EmployeeData[] tutorialEmployees = everyone.Where(employee => MiniGame.IsRealPlayer(employee)).ToArray();
        if (tutorialEmployees.Length == 0)
        {
            tutorialEmployees = everyone;
        }
        _tutorial.ShowTutorial("SUDDEN DEATH", _description, _tutorialScene, tutorialEmployees, true, tutorialTime - beatTime, true);

        await this.WaitSeconds(returnWaitTime);
    }

    public void StartSuddenDeath()
    {
        _started = true;
        OtmAudioManager.Instance.GameMusicInstance.setParameterByName("SuddenDeathActive", 1.0f);
    }

    private void SpawnParticipantAtPoint(MatchData matchData, EmployeeData participantData, Vector2 position)
    {
        Scientist scientist = _scientistScene.Instantiate<Scientist>();
        scientist.InitializeScientist(participantData, matchData.Modifiers);
        this.AddChild(scientist);
        scientist.GlobalPosition = position;

        _participants.Add(scientist);
    }

    private void HandleParticipantElimination(Scientist participant)
    {
        if (_participants.Count <= _survivorCount)
        {
            return;
        }

        _participants.Remove(participant);
        foreach (Scientist p in _participants)
        {
            p.HeldEmployeeData.TotalPoints++;
        }
        participant.QueueFree();

        if (_participants.Count <= _survivorCount)
        {
            OtmAudioManager.Instance.GameMusicInstance.setParameterByName("SuddenDeathActive", 0.0f);
        }
    }

    private async void HandleCountdown()
    {
        // The same countdown as mini-games, with each piece of text shown for one beat.
        float beatTime = OtmAudioManager.Instance.GetBeatTime();
        string[] countdown = new string[] {"3", "2", "1", "Go!"};
        BeatBreathing.Instance.StartCountdown(new int[] {1, 1, 1, 1});
        StartScreenEffects(beatTime * countdown.Length);
        // Fills the screen right as "Go!" appears.
        OtmDesktop.Instance?.ZoomIn(beatTime * (countdown.Length - 1));
        foreach (string text in countdown)
        {
            _centerScreenCountdown.ShowText(text, beatTime);
            await this.WaitSeconds(beatTime);
        }

        // Enable all participants.
        foreach (Scientist participant in _participants)
        {
            participant.ProcessMode = ProcessModeEnum.Inherit;
        }
    }

    // Turns on the same screen effects as mini-games. Mini-games build them up over the whole game, but here they reach
    // full strength after the given time and stay there.
    private void StartScreenEffects(float buildUpTime)
    {
        BeatBreathing.Instance.StartPulsing();
        ColorDrift.Instance.WallColorOverride = _background.GetNode<ColorRect>("BackgroundColor").Color;
        ColorDrift.Instance.Active = true;
        LiquidWarp.Instance.Active = true;
        CreateTween().TweenMethod(Callable.From<float>(SetScreenEffectStrength), 0.0f, 1.0f, buildUpTime);
    }

    private void SetScreenEffectStrength(float strength)
    {
        OtmScreenEffects.Instance.MiniGameProgress = strength;
        _camera.SwayProgress = strength;
    }

    private void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "SuddenDeath")
            {
                HandleCountdown();
            }
            // The music can loop past this marker during the tutorial too, before sudden death has started.
            else if (data.MarkerName == "MiniGameEnd" && _started)
            {
                float suddenDeathActive;
                OtmAudioManager.Instance.GameMusicInstance.getParameterByName("SuddenDeathActive", out suddenDeathActive);
                if (suddenDeathActive <= 0.5f)
                {
                    OtmAudioManager.Instance.GameMusicCallback -= OnGameMusicCallback;
                    OtmPauseMenu.Instance.DisallowPause(this);
                    OtmDesktop.Instance?.ZoomOut();
                    EmitSignal(SignalName.GameFinished);
                }
            }
        }
    }

    private void OnDeathAreaBodyEntered(Node2D body)
    {
        if (body is Scientist participant)
        {
            HandleParticipantElimination(participant);
        }
    }

    public override void _Ready()
    {
        base._Ready();

        // Let dust particles land on the ground.
        GroundOccluders.AddToScene(this, this);

        OtmAudioManager.Instance.GameMusicCallback += OnGameMusicCallback;
        _deathArea.BodyEntered += OnDeathAreaBodyEntered;
        OtmPauseMenu.Instance.AllowPause(this);
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        // Screen effects are kept going until now, so that players never see them switch off. Sudden death is only removed
        // once the screen is covered.
        BeatBreathing.Instance.StopPulsing();
        ColorDrift.Instance.Active = false;
        ColorDrift.Instance.WallColorOverride = null;
        LiquidWarp.Instance.Active = false;
        OtmScreenEffects.Instance.MiniGameProgress = 0.0f;
        // In case this is removed before it ends normally, such as by leaving for the main menu.
        OtmAudioManager.Instance.GameMusicCallback -= OnGameMusicCallback;
        OtmPauseMenu.Instance.DisallowPause(this);
    }
}
