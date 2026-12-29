using Godot;
using Godot.Collections;
using System;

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

    private PackedScene _scientistScene = GD.Load<PackedScene>("res://entities/scientist/scientist.tscn");
    private Array<Scientist> _participants = new Array<Scientist>();
    // Sudden death is over once only this many participants are left. They all win it.
    private int _survivorCount = 1;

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

    public void StartSuddenDeath()
    {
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
        float beatTime = OtmAudioManager.Instance.GetBeatTime();
        BeatBreathing.Instance.StartCountdown(new int[] {2, 2});

        _centerScreenCountdown.ShowText("Sudden", beatTime * 2.0f);
        await this.WaitSeconds(beatTime * 2.0f);

        _centerScreenCountdown.ShowText("Death", beatTime * 2.0f);
        await this.WaitSeconds(beatTime * 2.0f);

        // Enable all participants.
        foreach (Scientist participant in _participants)
        {
            participant.ProcessMode = ProcessModeEnum.Inherit;
        }
    }

    private void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        if (data.Type == FMOD.Studio.EVENT_CALLBACK_TYPE.TIMELINE_MARKER)
        {
            if (data.MarkerName == "SuddenDeath")
            {
                HandleCountdown();
            }
            else if (data.MarkerName == "MiniGameEnd")
            {
                float suddenDeathActive;
                OtmAudioManager.Instance.GameMusicInstance.getParameterByName("SuddenDeathActive", out suddenDeathActive);
                if (suddenDeathActive <= 0.5f)
                {
                    OtmAudioManager.Instance.GameMusicCallback -= OnGameMusicCallback;
                    OtmPauseMenu.Instance.DisallowPause(this);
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

        // In case this is removed before it ends normally, such as by leaving for the main menu.
        BeatBreathing.Instance.StopPulsing();
        OtmAudioManager.Instance.GameMusicCallback -= OnGameMusicCallback;
        OtmPauseMenu.Instance.DisallowPause(this);
    }
}
