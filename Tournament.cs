using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

// Shows a tournament between matches. GameManager plays the matches, then shows this again with the results.
// Matches without any real players are skipped here instead.
// The winners bracket, losers bracket and final match are each a screen tall, stacked top to bottom.
// Only the one with the next match is on screen, and the screen transition plays when that changes.
public partial class Tournament : Node2D
{
    private enum TournamentOption
    {
        // Goes to the next match first, and starts it once it's been zoomed in on.
        StartMatch,
        // Zooms back out if a match has been zoomed in on. Otherwise leaves the tournament.
        Back,
    }

    private const float WINDOW_RESIZE_DURATION = 0.3f;
    // Draws the match that's zoomed in on over the shade, which has a z index of 1.
    private const int ZOOMED_MATCH_Z_INDEX = 2;
    private static readonly Color DISABLED_MODULATE = new Color(1.0f, 1.0f, 1.0f, 0.35f);

    // StartMatch is false if the players chose to leave the tournament instead.
    [Signal]
    public delegate void TournamentFinishedEventHandler(bool startMatch);

    // Moved up and down to change which bracket is on screen, and scaled up to show the next match.
    [Export]
    private Node2D _pages;
    [Export]
    private TournamentBracket _winnersBracket;
    [Export]
    private TournamentBracket _losersBracket;
    [Export]
    private TournamentBracket _finalMatch;
    // Darkens everything around the match that's zoomed in on. Its alpha is animated.
    [Export]
    private ColorRect _zoomShade;
    // Holds the title and buttons of the bracket that's on screen. It's part of the bracket, so it never moves around it.
    // The match that's zoomed in on has its own buttons.
    [Export]
    private RetroWindow _buttonsWindow;
    // The title and the buttons.
    [Export]
    private VBoxContainer _windowContents;
    [Export]
    private Label _title;
    // Room left at each side of the window's contents.
    [Export]
    private float _buttonsPadding = 32.0f;
    [Export]
    private MenuOptionLabel _startMatchLabel;
    // To the right of start match.
    [Export]
    private MenuOptionLabel _backLabel;
    // Seconds to wait after showing the results of a match, before moving on to the next one.
    [Export]
    private float _pauseAfterResults = 0.5f;
    // Seconds to zoom in on the next match, or back out.
    [Export]
    private float _zoomDuration = 0.8f;
    // How much of the screen the next match fills, at most, once zoomed in on.
    [Export]
    private float _zoomScreenFraction = 0.85f;

    private TournamentData _data;
    private bool _startMatchEnabled = false;
    // Whether the next match is zoomed in on, or being zoomed in on.
    private bool _zoomedIn = false;
    private Tween _zoomTween = null;
    // Whether it's still zooming out. Nothing can be chosen until it's done, so pressing back twice doesn't also leave the tournament.
    private bool _zoomingOut = false;
    private Tween _buttonsWindowTween = null;
    // The window stays centered on this as it resizes.
    private float _buttonsCenterX = 0.0f;
    // Start match stays selected while it's disabled, but isn't highlighted until it can be used.
    private TournamentOption _selectedOption = TournamentOption.StartMatch;
    private StickPressTracker _stickPresses = new StickPressTracker();
    private bool _hasNewResults = false;
    // The screen transition, for going from one bracket to another.
    private Func<Task> _fadeToBlack;
    private Func<Task> _fadeFromBlack;
    // The players can't choose anything during the transition, since leaving plays it too.
    private bool _changingBracket = false;
    // Set once the players have chosen what to do, so no more input is accepted.
    private bool _finished = false;

    // Must be called after this is added to the tree, while the screen is black.
    // If a match was just played, its results stay hidden until StartShowingResults animates them.
    public void InitializeTournament(TournamentData data, bool hasNewResults, Func<Task> fadeToBlack, Func<Task> fadeFromBlack)
    {
        _data = data;
        _fadeToBlack = fadeToBlack;
        _fadeFromBlack = fadeFromBlack;
        _hasNewResults = hasNewResults;

        int shownMatchCount = hasNewResults ? _data.NextMatchIndex - 1 : _data.NextMatchIndex;
        foreach (TournamentBracket bracket in GetBrackets())
        {
            Font font = bracket.SetTextDetail(GetZoom(bracket));
            bracket.ShowTournament(_data, shownMatchCount);
            if (bracket == GetBracket(shownMatchCount))
            {
                SetButtonsFont(font);
            }
        }
        ShowBracket(GetBracket(shownMatchCount));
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
            FitButtonsWindow();
        }
        SetStartMatchEnabled(_startMatchLabel.Visible);
    }

    // Animates the results of the last match to finish, then moves the highlight on to the next one,
    // with a screen transition if it's in a different bracket.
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
        // The players may have left already, which plays the transition too.
        if (_finished)
        {
            return;
        }

        TournamentBracket nextBracket = GetBracket(_data.NextMatchIndex);
        if (nextBracket != finishedBracket)
        {
            _changingBracket = true;
            await _fadeToBlack();
            ShowBracket(nextBracket);
            await _fadeFromBlack();
            _changingBracket = false;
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

    // Changes to the given bracket straight away.
    private void ShowBracket(TournamentBracket bracket)
    {
        _pages.Position = GetPagesPosition(bracket);
        bracket.ShowTitle(_title);

        // Centers the title and buttons over a match, between it and the top of the screen.
        Rect2 matchBelow = bracket.GetMatchBelowButtons();
        _buttonsCenterX = bracket.Position.X + matchBelow.GetCenter().X;
        float top = Mathf.Round((matchBelow.Position.Y - _buttonsWindow.Size.Y) / 2.0f);
        _buttonsWindow.Position = new Vector2(0.0f, bracket.Position.Y + top);
        FitButtonsWindow(instant: true);
        CenterButtonsWindow();
    }

    // Where to move the pages so the given bracket fills the screen.
    private Vector2 GetPagesPosition(TournamentBracket bracket)
    {
        return -bracket.Position;
    }

    private void SetButtonsFont(Font font)
    {
        foreach (Label label in new Label[] { _title, _startMatchLabel, _backLabel })
        {
            // The same as the matches' text, which is scaled up with it.
            label.TextureFilter = CanvasItem.TextureFilterEnum.LinearWithMipmaps;
            label.AddThemeFontOverride("font", font);
        }
    }

    private void CenterButtonsWindow()
    {
        _buttonsWindow.Position = new Vector2(Mathf.Round(_buttonsCenterX - _buttonsWindow.Size.X / 2.0f), _buttonsWindow.Position.Y);
    }

    private void SetStartMatchEnabled(bool enabled)
    {
        _startMatchEnabled = enabled;
        _startMatchLabel.Modulate = enabled ? Colors.White : DISABLED_MODULATE;
        UpdateHighlights();
    }

    // Highlights the selected button, which is on the match while it's zoomed in on.
    private void UpdateHighlights()
    {
        bool startMatch = _selectedOption == TournamentOption.StartMatch && _startMatchEnabled;
        bool back = _selectedOption == TournamentOption.Back;
        _startMatchLabel.SetHighlighted(startMatch && _zoomedIn == false);
        _backLabel.SetHighlighted(back && _zoomedIn == false);

        BracketMatch match = GetNextMatch();
        match?.StartMatchLabel.SetHighlighted(startMatch && _zoomedIn);
        match?.BackLabel.SetHighlighted(back && _zoomedIn);
    }

    // Null once the tournament is finished.
    private BracketMatch GetNextMatch()
    {
        return GetBracket(_data.NextMatchIndex).GetMatchBox(_data.NextMatchIndex);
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

    private void ConfirmOption(TournamentOption option)
    {
        if (_finished || _changingBracket || _zoomingOut || (option == TournamentOption.StartMatch && _startMatchEnabled == false))
        {
            return;
        }

        if (option == TournamentOption.StartMatch)
        {
            if (_zoomedIn)
            {
                Finish(true);
            }
            else
            {
                ZoomIn();
            }
        }
        else if (_zoomedIn)
        {
            ZoomOut();
        }
        else
        {
            Finish(false);
        }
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
        EmitSignal(SignalName.TournamentFinished, startMatch);
    }

    // Zooms in on the match that's up next, and expands it to show its buttons.
    // The match can be started, or left again, without waiting for the zoom.
    private void ZoomIn()
    {
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        _zoomedIn = true;
        UpdateHighlights();

        TournamentBracket bracket = GetBracket(_data.NextMatchIndex);
        BracketMatch match = GetNextMatch();
        float zoom = GetZoom(bracket);
        // Relative to the pages, whatever their scale is now. Includes the buttons.
        Vector2 center = _pages.ToLocal(match.GlobalPosition) + match.GetExpandedSize() / 2.0f;

        match.ZIndex = ZOOMED_MATCH_Z_INDEX;
        match.SetShownScale(zoom);
        TweenZoom(match, GetViewportRect().Size / 2.0f - center * zoom, zoom, 1.0f);
    }

    // How much the given bracket is scaled up to zoom in on one of its matches.
    private float GetZoom(TournamentBracket bracket)
    {
        Vector2 fit = GetViewportRect().Size / bracket.GetExpandedMatchSize();
        return Mathf.Min(fit.X, fit.Y) * _zoomScreenFraction;
    }

    // Returns to the whole bracket, ready to go to the match again.
    private void ZoomOut()
    {
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        _zoomedIn = false;
        _zoomingOut = true;
        _selectedOption = TournamentOption.StartMatch;
        UpdateHighlights();

        BracketMatch match = GetNextMatch();
        TweenZoom(match, GetPagesPosition(GetBracket(_data.NextMatchIndex)), 1.0f, 0.0f);
        _zoomTween.Chain().TweenCallback(Callable.From(() =>
        {
            match.ZIndex = 0;
            match.SetShownScale(1.0f);
            _zoomingOut = false;
        }));
    }

    // The amount is how much to darken everything around the match, and to expand it to show its buttons.
    private void TweenZoom(BracketMatch match, Vector2 pagesPosition, float pagesScale, float amount)
    {
        // The players can go back before it has finished zooming in.
        _zoomTween?.Kill();
        _zoomTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        _zoomTween.TweenProperty(_pages, "scale", Vector2.One * pagesScale, _zoomDuration);
        _zoomTween.TweenProperty(_pages, "position", pagesPosition, _zoomDuration);
        _zoomTween.TweenProperty(_zoomShade, "modulate:a", amount, _zoomDuration);
        _zoomTween.TweenMethod(Callable.From<float>(match.SetExpansion), match.Expansion, amount, _zoomDuration);
    }

    // Resizes the window to fit what it has in it now. Its height stays the same.
    private void FitButtonsWindow(bool instant = false)
    {
        float width = _buttonsWindow.GetSizeForContent(new Vector2(_windowContents.GetCombinedMinimumSize().X + _buttonsPadding * 2.0f, 0.0f)).X;
        Vector2 size = new Vector2(width, _buttonsWindow.Size.Y);

        _buttonsWindowTween?.Kill();
        if (instant)
        {
            _buttonsWindow.Size = size;
            return;
        }
        _buttonsWindowTween = CreateTween().SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _buttonsWindowTween.TweenProperty(_buttonsWindow, "size", size, WINDOW_RESIZE_DURATION);
    }

    // Buttons on a match only work while it's zoomed in on, and the others only work while it isn't.
    private void ConnectButton(MenuOptionLabel label, TournamentOption option, bool onMatch)
    {
        label.MouseEntered += () =>
        {
            if (onMatch == _zoomedIn)
            {
                SelectOption(option);
            }
        };
        label.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
            {
                label.AcceptEvent();
                // Double clicking the button that goes to the match also starts it.
                bool startsMatch = option == TournamentOption.StartMatch && mouseEvent.DoubleClick;
                if (onMatch == _zoomedIn || (onMatch == false && startsMatch))
                {
                    ConfirmOption(option);
                }
            }
        };
    }

    public override void _Ready()
    {
        base._Ready();

        _buttonsWindow.Resized += CenterButtonsWindow;
        ConnectButton(_startMatchLabel, TournamentOption.StartMatch, onMatch: false);
        ConnectButton(_backLabel, TournamentOption.Back, onMatch: false);
        foreach (TournamentBracket bracket in GetBrackets())
        {
            foreach (BracketMatch match in bracket.GetMatches())
            {
                ConnectButton(match.StartMatchLabel, TournamentOption.StartMatch, onMatch: true);
                ConnectButton(match.BackLabel, TournamentOption.Back, onMatch: true);
            }
        }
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
            ConfirmOption(_selectedOption);
        }
        else if (action == Settings.InputAction.BACK)
        {
            ConfirmOption(TournamentOption.Back);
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
