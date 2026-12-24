using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

// Shows a tournament between matches. GameManager plays the matches, then shows this again with the results.
// Matches without any real players are skipped here instead.
// The winners bracket, losers bracket and final match are each a screen tall, stacked top to bottom,
// and the view scrolls to whichever one has the next match.
public partial class Tournament : Node2D
{
    private enum TournamentOption
    {
        StartMatch,
        Back,
    }

    private static readonly Color DISABLED_MODULATE = new Color(1.0f, 1.0f, 1.0f, 0.35f);

    // StartMatch is false if the players chose to leave the tournament instead.
    [Signal]
    public delegate void TournamentFinishedEventHandler(bool startMatch);

    // Moved up and down to scroll between the brackets.
    [Export]
    private Node2D _pages;
    [Export]
    private TournamentBracket _winnersBracket;
    [Export]
    private TournamentBracket _losersBracket;
    [Export]
    private TournamentBracket _finalMatch;
    [Export]
    private MenuOptionLabel _startMatchLabel;
    // To the right of start match. Leaves the tournament.
    [Export]
    private MenuOptionLabel _backLabel;
    // Seconds to wait after showing the results of a match, before moving on to the next one.
    [Export]
    private float _pauseAfterResults = 0.5f;
    // Seconds to scroll from one bracket to another.
    [Export]
    private float _scrollDuration = 0.8f;
    // Seconds to zoom in on the next match once it's started.
    [Export]
    private float _startZoomDuration = 0.8f;
    // How much of the screen the next match fills, at most, once zoomed in on.
    [Export]
    private float _startZoomScreenFraction = 0.7f;
    // Seconds to hold on the zoomed in match before moving on.
    [Export]
    private float _startZoomHold = 1.0f;

    private TournamentData _data;
    private bool _startMatchEnabled = false;
    // Start match stays selected while it's disabled, but isn't highlighted until it can be used.
    private TournamentOption _selectedOption = TournamentOption.StartMatch;
    private StickPressTracker _stickPresses = new StickPressTracker();
    private bool _hasNewResults = false;
    // Set once the players have chosen what to do, so no more input is accepted.
    private bool _finished = false;

    // Must be called after this is added to the tree.
    // If a match was just played, its results stay hidden until StartShowingResults animates them.
    public void InitializeTournament(TournamentData data, bool hasNewResults)
    {
        _data = data;
        _hasNewResults = hasNewResults;

        int shownMatchCount = hasNewResults ? _data.NextMatchIndex - 1 : _data.NextMatchIndex;
        foreach (TournamentBracket bracket in GetBrackets())
        {
            bracket.ShowTournament(_data, shownMatchCount);
        }
        _pages.Position = GetScrollPosition(GetBracket(shownMatchCount));
        GetBracket(shownMatchCount).StartHighlight(shownMatchCount);
        SetStartMatchEnabled(false);
    }

    // Animates any new results, then skips matches one at a time until there's one with a real player, or the bracket is finished.
    // Should be called once the players can see the screen.
    public async void StartShowingResults()
    {
        if (_hasNewResults)
        {
            await ShowLastResults();
        }

        while (_finished == false && _data.IsFinished == false && _data.IsNextMatchAllAI())
        {
            OTMLogger.Instance.Info(this, $"Skipping match {_data.NextMatchIndex + 1}, since it's all AI.");
            _data.SkipNextMatch();
            // Skipped matches count as played, so they aren't skipped differently after a load.
            OTMSaveData.Instance.SaveTournament(_data);
            await ShowLastResults();
        }

        // The players may have left during an animation.
        if (_finished)
        {
            return;
        }

        // There's nothing left to start once the tournament is finished.
        _startMatchLabel.Visible = _data.IsFinished == false;
        if (_startMatchLabel.Visible == false)
        {
            _selectedOption = TournamentOption.Back;
        }
        SetStartMatchEnabled(_startMatchLabel.Visible);
    }

    // Animates the results of the last match to finish, then moves the highlight on to the next one,
    // scrolling to its bracket if it's in a different one.
    private async Task ShowLastResults()
    {
        int finishedIndex = _data.NextMatchIndex - 1;
        TournamentBracket finishedBracket = GetBracket(finishedIndex);
        await finishedBracket.PlayMatchResults(_data, finishedIndex);
        // Players who moved to another bracket just appear there, since it's off screen.
        foreach (TournamentBracket bracket in GetBrackets())
        {
            if (bracket != finishedBracket)
            {
                bracket.ShowTournament(_data, _data.NextMatchIndex);
            }
        }
        await ToSignal(GetTree().CreateTimer(_pauseAfterResults), SceneTreeTimer.SignalName.Timeout);

        await finishedBracket.StopHighlight();
        TournamentBracket nextBracket = GetBracket(_data.NextMatchIndex);
        if (nextBracket != finishedBracket)
        {
            Tween scrollTween = CreateTween().SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            scrollTween.TweenProperty(_pages, "position", GetScrollPosition(nextBracket), _scrollDuration);
            await ToSignal(scrollTween, Tween.SignalName.Finished);
        }
        nextBracket.StartHighlight(_data.NextMatchIndex);
    }

    private TournamentBracket[] GetBrackets()
    {
        return new TournamentBracket[] { _winnersBracket, _losersBracket, _finalMatch };
    }

    // The bracket that has the given match. Once the tournament is finished, that's the final match.
    private TournamentBracket GetBracket(int matchIndex)
    {
        if (matchIndex >= _data.MatchCount)
        {
            return _finalMatch;
        }

        return _data.GetMatchBracket(matchIndex) switch
        {
            BracketType.Winners => _winnersBracket,
            BracketType.Losers => _losersBracket,
            _ => _finalMatch,
        };
    }

    // Where to move the pages so the given bracket fills the screen.
    private Vector2 GetScrollPosition(TournamentBracket bracket)
    {
        return -bracket.Position;
    }

    private void SetStartMatchEnabled(bool enabled)
    {
        _startMatchEnabled = enabled;
        _startMatchLabel.Modulate = enabled ? Colors.White : DISABLED_MODULATE;
        UpdateHighlights();
    }

    private void UpdateHighlights()
    {
        _startMatchLabel.SetHighlighted(_selectedOption == TournamentOption.StartMatch && _startMatchEnabled);
        _backLabel.SetHighlighted(_selectedOption == TournamentOption.Back);
    }

    // Start match can't be selected while it's disabled.
    private void SelectOption(TournamentOption option)
    {
        if (_finished || (option == TournamentOption.StartMatch && _startMatchEnabled == false))
        {
            return;
        }

        if (option != _selectedOption)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll);
        }
        _selectedOption = option;
        UpdateHighlights();
    }

    private void Finish(bool startMatch)
    {
        if (_finished || (startMatch && _startMatchEnabled == false))
        {
            return;
        }

        OTMLogger.Instance.Info(this, startMatch ? "Starting tournament match." : "Exiting tournament.");
        _finished = true;
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        if (startMatch)
        {
            ZoomToNextMatchThenFinish();
        }
        else
        {
            EmitSignal(SignalName.TournamentFinished, false);
        }
    }

    // Zooms in on the match about to be played while the buttons fade out, then finishes.
    private async void ZoomToNextMatchThenFinish()
    {
        BracketMatch match = GetBracket(_data.NextMatchIndex).GetMatchBox(_data.NextMatchIndex);
        if (match != null)
        {
            // The match's center and size relative to the pages, which aren't scaled yet.
            Vector2 center = _pages.ToLocal(match.GetGlobalTransform() * (match.Size / 2.0f));
            Vector2 screenSize = GetViewportRect().Size;
            float zoom = Mathf.Min(screenSize.X / match.Size.X, screenSize.Y / match.Size.Y) * _startZoomScreenFraction;

            Tween zoomTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
            zoomTween.TweenProperty(_pages, "scale", Vector2.One * zoom, _startZoomDuration);
            zoomTween.TweenProperty(_pages, "position", screenSize / 2.0f - center * zoom, _startZoomDuration);
            zoomTween.TweenProperty(_startMatchLabel.GetParent<Control>(), "modulate:a", 0.0f, _startZoomDuration);
            await ToSignal(zoomTween, Tween.SignalName.Finished);
            await ToSignal(GetTree().CreateTimer(_startZoomHold), SceneTreeTimer.SignalName.Timeout);
        }

        EmitSignal(SignalName.TournamentFinished, true);
    }

    private void OnBackGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            _backLabel.AcceptEvent();
            Finish(false);
        }
    }

    private void OnStartMatchGuiInput(InputEvent @event)
    {
        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            _startMatchLabel.AcceptEvent();
            Finish(true);
        }
    }

    public override void _Ready()
    {
        base._Ready();

        _startMatchLabel.GuiInput += OnStartMatchGuiInput;
        _startMatchLabel.MouseEntered += () => SelectOption(TournamentOption.StartMatch);
        _backLabel.GuiInput += OnBackGuiInput;
        _backLabel.MouseEntered += () => SelectOption(TournamentOption.Back);
    }

    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        // Mouse input is handled by each button.
        if (@event is InputEventMouse)
        {
            return;
        }

        Settings.InputAction action = Settings.InputAction.NONE;
        if (@event is InputEventKey keyEvent)
        {
            action = OTMSaveData.Instance.Settings.GetActionFromKey(keyEvent.Keycode);
        }
        else if (@event is InputEventJoypadButton buttonEvent)
        {
            action = OTMSaveData.Instance.Settings.GetActionFromButton(buttonEvent.ButtonIndex);
        }
        else if (@event is InputEventJoypadMotion motionEvent)
        {
            action = OTMSaveData.Instance.Settings.GetActionFromAxis(motionEvent.Axis);
        }

        // Axis motion is handled before the press check, so releasing the stick resets it.
        if (action == Settings.InputAction.MOVE_AXIS)
        {
            HandleMoveAxis(@event as InputEventJoypadMotion);
            return;
        }

        // Only accept initial presses (no releases or holds).
        if (@event.IsPressed() == false || @event.IsEcho())
        {
            return;
        }

        if (action == Settings.InputAction.MOVE_LEFT)
        {
            SelectOption(TournamentOption.StartMatch);
        }
        else if (action == Settings.InputAction.MOVE_RIGHT)
        {
            SelectOption(TournamentOption.Back);
        }
        else if (action == Settings.InputAction.JUMP || action == Settings.InputAction.CONFIRM)
        {
            Finish(_selectedOption == TournamentOption.StartMatch);
        }
        else if (action == Settings.InputAction.BACK)
        {
            Finish(false);
        }
    }

    private void HandleMoveAxis(InputEventJoypadMotion motion)
    {
        int direction = _stickPresses.GetPress(motion);
        if (direction != 0)
        {
            SelectOption(direction < 0 ? TournamentOption.StartMatch : TournamentOption.Back);
        }
    }
}
