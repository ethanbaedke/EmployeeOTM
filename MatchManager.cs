using Godot;
using System;
using System.Threading.Tasks;
using Godot.Collections;
using FMOD.Studio;
using FmodGodot;
using FMOD;
using System.Runtime.InteropServices;
using System.Linq;

public partial class MatchManager : Node2D
{
    [Export]
    private MiniGameSelection _miniGameSelection;
    [Export]
    private MatchPlacement _matchPlacement;
    [Export]
    private StarSheet _starSheet;
    [Export]
    private MiniGameResults _miniGameResults;
    [Export]
    private Panel _resultsShadow;
    [Export]
    private SingleWinnerDisplay _singleWinnerDisplay;
    [Export]
    private DoubleWinnerDisplay _doubleWinnerDisplay;
    // Announces sudden death over the star sheet.
    [Export]
    private CenterScreenCountdown _centerScreenText;
    // Darkens the star sheet behind the sudden death announcement.
    [Export]
    private ColorRect _suddenDeathShadow;
    [Export]
    private Introduction _introduction;
    [Export]
    private ModifierSelection _modifierSelection;
    [Export]
    private AnimationPlayer _matchFlowAnimPlayer;

    // "SUDDEN DEATH" moves in and out over this many beats, like the mini-game countdowns,
    // and holds in the center for this many extra seconds in between.
    private const float SUDDEN_DEATH_ANNOUNCEMENT_BEATS = 2.0f;
    private const float SUDDEN_DEATH_ANNOUNCEMENT_HOLD = 1.5f;
    // How long the star sheet takes to darken behind the announcement. How dark it gets is the shadow's color.
    private const float SUDDEN_DEATH_SHADOW_FADE_TIME = 0.25f;

    private MatchData _matchData;
    // How many players win the current match: one in a single game or a tournament's final match, two in other tournament matches.
    private int _winnerCount = 1;
    private PackedScene _suddenDeathScene = GD.Load<PackedScene>("res://minigames/sudden_death/sudden_death.tscn");

    // Returns everyone from first to last place once the match is over, with the black panel covering the screen.
    // The given number of players win it, which must be 1 or 2. Ties for a winning spot are settled by sudden death.
    public async Task<EmployeeData[]> StartMatchLoop(EmployeeData[] employeeData, int winnerCount = 1)
    {
        OTMLogger.Instance.Info(this, "Starting match loop.");
        // The game can be paused at any point in the match, including between mini-games.
        OtmPauseMenu.Instance.AllowPause(this);
        _matchData = new MatchData();
        _matchData.Employees = employeeData;
        _winnerCount = winnerCount;

        // Employees can play more than one match in a tournament, so clear points from their last one.
        foreach (EmployeeData data in _matchData.Employees)
        {
            data.TotalPoints = 0;
            data.PointsToAwardFromLastMiniGame = 0;
            data.MiniGamePointTracker = 0;
        }

        _starSheet.InitializeStarSheet(_matchData);

        // Play intro.
        OtmAudioManager.Instance.GameMusicInstance.setParameterByName("BuildupIndex", 1.0f);
        _introduction.Visible = true;
        _matchFlowAnimPlayer.Play("black_panel_out");
        await _introduction.PlayIntroduction(_matchData);

        // Match loop.
        while (true)
        {
            // Select a mini-game.
            OtmAudioManager.Instance.GameMusicInstance.setParameterByName("BuildupIndex", 2.0f);
            _miniGameSelection.ClearHighlight();
            _matchFlowAnimPlayer.Play("mini_game_selection_in");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            PackedScene miniGameScene = await _miniGameSelection.SelectMiniGame();

            // Go to mini-game.
            _matchFlowAnimPlayer.Play("black_panel_in");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            _miniGameResults.Visible = false;
            _resultsShadow.Modulate = new Color(0.0f, 0.0f, 0.0f, 0.0f);
            _miniGameSelection.Visible = false;
            _introduction.Visible = false;
            MiniGame miniGameInstance = miniGameScene.Instantiate<MiniGame>();
            this.AddChild(miniGameInstance);
            miniGameInstance.InitializeMiniGame(_matchData);
            _matchFlowAnimPlayer.Play("black_panel_out");
            await miniGameInstance.PlayTutorial();
            await miniGameInstance.StartMiniGame();

            // Play mini-game.
            await ToSignal(miniGameInstance, "GameFinished");

            // Clean up mini-game.
            _matchFlowAnimPlayer.Play("black_panel_in");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            miniGameInstance.QueueFree();
            _matchFlowAnimPlayer.Play("black_panel_out");

            // Show mini-game results.
            _miniGameResults.InitializeMiniGameResults(_matchData);
            _miniGameResults.Visible = true;
            await _miniGameResults.PlayResultsAnimation();
            Tween resultsShadowTween = CreateTween();
            resultsShadowTween.TweenProperty(_resultsShadow, "modulate", new Color(0.0f, 0.0f, 0.0f, 0.5f), OtmAudioManager.Instance.GetBeatTime());

            // Award stars.
            _starSheet.PlaceExistingStars(_matchData);
            _matchFlowAnimPlayer.Play("star_sheet_in");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            Array<EmployeeData> matchWinners = await _starSheet.PlaceNewStars(_matchData);

            // Match over.
            if (matchWinners.Count > 0)
            {
                await HandleMatchOver();
                OtmPauseMenu.Instance.DisallowPause(this);
                return _matchData.GetPlacement();
            }
            // Match continuing.
            else
            {
                // Get rid of the star sheet and continue.
                _matchFlowAnimPlayer.Play("star_sheet_out");
                await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            }

            /*
            // Select modifier.
            EmployeeData selectingEmployeeData = GetEmployeeForModifierSelection();
            _modifierSelection.InitializeSelection(selectingEmployeeData);
            _matchFlowAnimPlayer.Play("modifier_selection_in");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            _modifierSelection.EnableSelection();
            Variant[] selectionMadeReturnValues = await ToSignal(_modifierSelection, "SelectionMade");
            MatchData.MatchModifier selectedModifier = (MatchData.MatchModifier)selectionMadeReturnValues[0].As<int>();
            if (_matchData.Modifiers.ContainsKey(selectedModifier))
            {
                _matchData.Modifiers[selectedModifier]++;
            }
            else
            {
                _matchData.Modifiers[selectedModifier] = 1;
            }
            _matchFlowAnimPlayer.Play("modifier_selection_out");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            */

            // Reset point tracking.
            foreach (EmployeeData data in _matchData.Employees)
            {
                data.PointsToAwardFromLastMiniGame = 0;
                data.MiniGamePointTracker = 0;
            }
        }
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        // In case the match is left partway through, such as by leaving for the main menu.
        OtmPauseMenu.Instance.DisallowPause(this);
    }

    // Used when the game manager needs a black panel for a loading screen while a match isn't going on.
    public async Task BlackPanelInExternal()
    {
        _matchFlowAnimPlayer.Play("black_panel_in");
        await ToSignal(_matchFlowAnimPlayer, "animation_finished");
    }
    public async Task BlackPanelOutExternal()
    {
        _matchFlowAnimPlayer.Play("black_panel_out");
        await ToSignal(_matchFlowAnimPlayer, "animation_finished");
    }

    private EmployeeData GetEmployeeForModifierSelection()
    {
        // TODO: Select employee in last place.
        return _matchData.Employees[0];
    }

    // Called once someone has reached the star target.
    private async Task HandleMatchOver()
    {
        OTMLogger.Instance.Info(this, "Match finished.");

        // Tiebreak in case more players are tied for the last winning spots than there are spots.
        // Players ahead of the tie have already won, and sit sudden death out.
        int tiedPoints = _matchData.GetPlacement()[_winnerCount - 1].TotalPoints;
        Array<EmployeeData> tiedPlayers = new Array<EmployeeData>(_matchData.Employees.Where(data => data.TotalPoints == tiedPoints));
        int spotsLeft = _winnerCount - _matchData.Employees.Count(data => data.TotalPoints > tiedPoints);
        bool suddenDeathNeeded = tiedPlayers.Count > spotsLeft;

        // Announce sudden death on the star sheet before leaving it.
        if (suddenDeathNeeded)
        {
            OTMLogger.Instance.Info(this, $"{tiedPlayers.Count} players tied for {spotsLeft} winning spot(s). Starting sudden death.");
            await _starSheet.HighlightRows(_matchData, tiedPlayers);
            float announcementTime = SUDDEN_DEATH_ANNOUNCEMENT_BEATS * OtmAudioManager.Instance.GetBeatTime();
            // The star sheet stays darkened until the black panel covers it.
            Tween shadowTween = CreateTween();
            shadowTween.TweenProperty(_suddenDeathShadow, "modulate", Colors.White, SUDDEN_DEATH_SHADOW_FADE_TIME);
            _centerScreenText.ShowText("SUDDEN DEATH", announcementTime, SUDDEN_DEATH_ANNOUNCEMENT_HOLD);
            await this.WaitSeconds(announcementTime + SUDDEN_DEATH_ANNOUNCEMENT_HOLD);
        }

        _matchFlowAnimPlayer.Play("black_panel_in");
        await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
        _miniGameResults.Visible = false;
        _resultsShadow.Modulate = new Color(0.0f, 0.0f, 0.0f, 0.0f);
        _starSheet.Visible = false;
        _suddenDeathShadow.Modulate = Colors.Transparent;

        if (suddenDeathNeeded)
        {
            SuddenDeath suddenDeath = _suddenDeathScene.Instantiate<SuddenDeath>();
            this.AddChild(suddenDeath);
            suddenDeath.InitializeSuddenDeath(_matchData, tiedPlayers, spotsLeft);
            _matchFlowAnimPlayer.Play("black_panel_out");
            // Owned by the sudden death, so it waits out a pause and is dropped if the players leave for the main menu.
            await suddenDeath.WaitSeconds(1.0f);
            suddenDeath.StartSuddenDeath();
            await ToSignal(suddenDeath, SuddenDeath.SignalName.GameFinished);
            _matchFlowAnimPlayer.Play("black_panel_in");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            suddenDeath.QueueFree();
        }

        // Show match placement. Skipped when two players advance in a tournament, since only who advances matters.
        if (_winnerCount == 1)
        {
            _matchPlacement.Visible = true;
            _matchPlacement.ShowPlacement(_matchData);
            _matchFlowAnimPlayer.Play("black_panel_out");
            await this.WaitSeconds(2.0f);
            _matchFlowAnimPlayer.Play("black_panel_in");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            _matchPlacement.Visible = false;
        }

        // Show the winners.
        EmployeeData[] placement = _matchData.GetPlacement();
        Control winnerDisplay;
        if (_winnerCount == 2)
        {
            _doubleWinnerDisplay.SetWinners(placement[0], placement[1]);
            winnerDisplay = _doubleWinnerDisplay;
        }
        else
        {
            _singleWinnerDisplay.SetWinner(placement[0]);
            winnerDisplay = _singleWinnerDisplay;
        }
        winnerDisplay.Visible = true;
        _matchFlowAnimPlayer.Play("black_panel_out");
        await this.WaitSeconds(4.0f);
        _matchFlowAnimPlayer.Play("black_panel_in");
        await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
        winnerDisplay.Visible = false;

        return;
    }
}
