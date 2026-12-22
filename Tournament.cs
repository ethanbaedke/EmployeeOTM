using Godot;
using System;
using System.Threading.Tasks;

// Shows a tournament between matches. GameManager plays the matches, then shows this again with the results.
// Matches without any real players are skipped here instead.
// The winners bracket, losers bracket and final match are each a screen tall, stacked top to bottom,
// and the view scrolls to whichever one has the next match.
public partial class Tournament : Node2D
{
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
    // Seconds to wait after showing the results of a match, before moving on to the next one.
    [Export]
    private float _pauseAfterResults = 0.5f;
    // Seconds to scroll from one bracket to another.
    [Export]
    private float _scrollDuration = 0.8f;

    private TournamentData _data;
    private bool _startMatchEnabled = false;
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
            await ShowLastResults();
        }

        // The players may have left during an animation.
        if (_finished)
        {
            return;
        }

        // There's nothing left to start once the tournament is finished.
        _startMatchLabel.Visible = _data.IsFinished == false;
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
        // It's the only option, so it's always selected when it can be used.
        _startMatchLabel.SetHighlighted(enabled);
    }

    private void Finish(bool startMatch)
    {
        if (_finished || (startMatch && _startMatchEnabled == false))
        {
            return;
        }

        OTMLogger.Instance.Info(this, startMatch ? "Starting tournament match." : "Exiting tournament.");
        _finished = true;
        EmitSignal(SignalName.TournamentFinished, startMatch);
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
    }

    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        // Only accept initial presses (no releases or holds).
        if (@event.IsPressed() == false || @event.IsEcho())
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

        if (action == Settings.InputAction.JUMP || action == Settings.InputAction.CONFIRM)
        {
            Finish(true);
        }
        else if (action == Settings.InputAction.BACK)
        {
            Finish(false);
        }
    }
}
