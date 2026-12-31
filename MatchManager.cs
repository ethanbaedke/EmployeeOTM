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
    // Announces sudden death, and covers the screen while it loads.
    [Export]
    private SuddenDeathPanel _suddenDeathPanel;
    [Export]
    private Introduction _introduction;
    [Export]
    private ModifierSelection _modifierSelection;
    [Export]
    private AnimationPlayer _matchFlowAnimPlayer;

    private MatchData _matchData;
    // How many players win the current match: one in a single game or a tournament's final match, two in other tournament matches.
    private int _winnerCount = 1;
    private PackedScene _suddenDeathScene = GD.Load<PackedScene>("res://minigames/sudden_death/sudden_death.tscn");

    // Returns everyone from first to last place once the match is over, with the screen black.
    // The given number of players win it, which must be 1 or 2. Ties for a winning spot are settled by sudden death.
    // If given, placementDecided is called with the same order as soon as it's final, before the winners are shown.
    // With waitForContinue, a single winner is shown until a player presses continue, instead of for a few seconds.
    public async Task<EmployeeData[]> StartMatchLoop(EmployeeData[] employeeData, int winnerCount = 1, Action<EmployeeData[]> placementDecided = null, bool waitForContinue = false)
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
            data.LastMiniGameScore = 0;
        }

        _starSheet.InitializeStarSheet(_matchData);

        // Play intro.
        OtmAudioManager.Instance.GameMusicInstance.setParameterByName("BuildupIndex", 1.0f);
        _introduction.Visible = true;
        _matchFlowAnimPlayer.Play("fade_from_black");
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
            _matchFlowAnimPlayer.Play("fade_to_black");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            _miniGameResults.Visible = false;
            _resultsShadow.Modulate = new Color(0.0f, 0.0f, 0.0f, 0.0f);
            _miniGameSelection.Visible = false;
            _introduction.EndIntroduction();
            MiniGame miniGameInstance = miniGameScene.Instantiate<MiniGame>();
            this.AddChild(miniGameInstance);
            miniGameInstance.InitializeMiniGame(_matchData);
            _matchFlowAnimPlayer.Play("fade_from_black");
            await miniGameInstance.PlayTutorial();
            await miniGameInstance.StartMiniGame();

            // Play mini-game.
            await ToSignal(miniGameInstance, "GameFinished");

            // Clean up mini-game.
            _matchFlowAnimPlayer.Play("fade_to_black");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            miniGameInstance.QueueFree();
            _matchFlowAnimPlayer.Play("fade_from_black");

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
                await HandleMatchOver(placementDecided, waitForContinue);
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
                data.LastMiniGameScore = 0;
            }
        }
    }

    // Plays the sounds that go with the match flow animations. The screen transition sounds like an old TV turning off
    // and on. Every transition plays through this animation player, so this covers them all.
    private void OnMatchFlowAnimationStarted(StringName animationName)
    {
        if (animationName == "fade_from_black")
        {
            // Not muted, since the transition is also used on the attract screen.
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.TvIn, ignoreMute: true);
        }
        else if (animationName == "fade_to_black")
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.TvOut, ignoreMute: true);
        }
        else if (animationName == "star_sheet_in" || animationName == "star_sheet_out"
            || animationName == "mini_game_selection_in" || animationName == "mini_game_selection_out")
        {
            // These open and close like windows on a computer.
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.MouseClick);
        }
    }

    public override void _Ready()
    {
        base._Ready();

        _matchFlowAnimPlayer.AnimationStarted += OnMatchFlowAnimationStarted;
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        // In case the match is left partway through, such as by leaving for the main menu.
        OtmPauseMenu.Instance.DisallowPause(this);
    }

    // Used when the game manager needs to load something while a match isn't going on.
    public async Task FadeToBlack()
    {
        _matchFlowAnimPlayer.Play("fade_to_black");
        await ToSignal(_matchFlowAnimPlayer, "animation_finished");
    }
    public async Task FadeFromBlack()
    {
        _matchFlowAnimPlayer.Play("fade_from_black");
        await ToSignal(_matchFlowAnimPlayer, "animation_finished");
    }

    private EmployeeData GetEmployeeForModifierSelection()
    {
        // TODO: Select employee in last place.
        return _matchData.Employees[0];
    }

    // Called once someone has reached the star target.
    private async Task HandleMatchOver(Action<EmployeeData[]> placementDecided, bool waitForContinue)
    {
        OTMLogger.Instance.Info(this, "Match finished.");

        // Tiebreak in case more players are tied for the last winning spots than there are spots.
        // Players ahead of the tie have already won, and sit sudden death out.
        int tiedPoints = _matchData.GetPlacement()[_winnerCount - 1].TotalPoints;
        Array<EmployeeData> tiedPlayers = new Array<EmployeeData>(_matchData.Employees.Where(data => data.TotalPoints == tiedPoints));
        int spotsLeft = _winnerCount - _matchData.Employees.Count(data => data.TotalPoints > tiedPoints);
        bool suddenDeathNeeded = tiedPlayers.Count > spotsLeft;

        // Cover the star sheet.
        if (suddenDeathNeeded)
        {
            OTMLogger.Instance.Info(this, $"{tiedPlayers.Count} players tied for {spotsLeft} winning spot(s). Starting sudden death.");
            await _suddenDeathPanel.RiseIn();
        }
        else
        {
            _matchFlowAnimPlayer.Play("fade_to_black");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
        }

        _miniGameResults.Visible = false;
        _resultsShadow.Modulate = new Color(0.0f, 0.0f, 0.0f, 0.0f);
        _starSheet.Visible = false;

        if (suddenDeathNeeded)
        {
            SuddenDeath suddenDeath = _suddenDeathScene.Instantiate<SuddenDeath>();
            this.AddChild(suddenDeath);
            suddenDeath.InitializeSuddenDeath(_matchData, tiedPlayers, spotsLeft);
            await _suddenDeathPanel.Linger();
            // The tutorial starts while the panel is still on its way out, like it does for mini-games.
            _ = _suddenDeathPanel.RiseOut();
            await suddenDeath.PlayTutorial();
            suddenDeath.StartSuddenDeath();
            await ToSignal(suddenDeath, SuddenDeath.SignalName.GameFinished);
            _matchFlowAnimPlayer.Play("fade_to_black");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            suddenDeath.QueueFree();
        }

        EmployeeData[] placement = _matchData.GetPlacement();
        placementDecided?.Invoke(placement);

        // Show match placement. Skipped when two players advance in a tournament, since only who advances matters.
        if (_winnerCount == 1)
        {
            _matchPlacement.Visible = true;
            _matchPlacement.ShowPlacement(_matchData);
            _matchFlowAnimPlayer.Play("fade_from_black");
            await this.WaitSeconds(2.0f);
            _matchFlowAnimPlayer.Play("fade_to_black");
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            _matchPlacement.Visible = false;
        }

        // Show the winners.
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
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Cheer);
        _matchFlowAnimPlayer.Play("fade_from_black");
        if (waitForContinue && _winnerCount == 1)
        {
            // Wait for the fade to finish first, so a stray press can't skip the winner.
            await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
            await _singleWinnerDisplay.WaitForContinue();
        }
        else
        {
            await this.WaitSeconds(4.0f);
        }
        _matchFlowAnimPlayer.Play("fade_to_black");
        await ToSignal(_matchFlowAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);
        winnerDisplay.Visible = false;

        return;
    }
}
