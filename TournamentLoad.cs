using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

// Lists every saved tournament, most recently played first.
// Choosing one moves it aside and offers to load or delete it. Shown by Attract, in the same window as the main menu.
public partial class TournamentLoad : Control
{
    private enum LoadState
    {
        // Not accepting input yet.
        Opening,
        ChoosingSave,
        // Moving between choosing a save and choosing what to do with it. No input is accepted.
        Animating,
        ChoosingAction,
        // Asking whether to really delete the chosen save.
        ConfirmingDelete,
        // Leaving the scene, so no more input is accepted.
        Finished,
    }

    // Ordered to match _actionLabels.
    private enum SaveAction
    {
        Load,
        Delete,
        // Returns to the list.
        Back,
    }

    // Loaded is false if the players went back instead, or deleted the last save. Otherwise, the save is in ChosenSave.
    [Signal]
    private delegate void LoadFinishedEventHandler(bool loaded);

    // Scrolls the list when there are more saves than fit on screen.
    [Export]
    private ScrollContainer _scroll;
    [Export]
    private VBoxContainer _saveList;
    // Copied once for each save. Never shown itself.
    // Its minimum width is the most room a save gets, both in the list and beside the actions.
    [Export]
    private MenuOptionLabel _saveTemplate;
    // Shown instead of the list when there's nothing to load.
    [Export]
    private Label _emptyLabel;
    // Leaves the screen. Selected after the last save, and faded out with the list.
    [Export]
    private MenuOptionLabel _backLabel;
    // Holds the action buttons, and is faded in and out with them.
    [Export]
    private Control _actions;
    // Ordered to match SaveAction.
    [Export]
    private MenuOptionLabel[] _actionLabels = new MenuOptionLabel[3];
    // Asks whether to delete the chosen save. Shown in place of the actions, and faded in and out the same way.
    [Export]
    private Control _deleteConfirm;
    // Yes, then no.
    [Export]
    private MenuOptionLabel[] _deleteConfirmLabels = new MenuOptionLabel[2];
    // How far across the menu the middle of the chosen save moves to while its actions are shown.
    // It's centered vertically.
    [Export]
    private float _chosenSaveCenterX = 445.0f;
    // The list is as tall as its saves within these limits, and scrolls past the maximum.
    [Export]
    private float _minListHeight = 240.0f;
    [Export]
    private float _maxListHeight = 640.0f;
    // Seconds for each step of moving between the list and the actions.
    [Export]
    private float _transitionDuration = 0.35f;

    private List<TournamentSave> _saves = new List<TournamentSave>();
    // Ordered to match _saves.
    private List<MenuOptionLabel> _saveLabels = new List<MenuOptionLabel>();
    // An index into _saves, or one past the last save for the back button.
    private int _selectedIndex = 0;
    private SaveAction _selectedAction = SaveAction.Load;
    // Which delete confirmation button is highlighted.
    private bool _deleteYesHighlighted = false;
    // Stands in for the chosen save while it's moved aside, since the list controls where its own labels go.
    private MenuOptionLabel _chosenCopy = null;
    private LoadState _state = LoadState.Opening;
    // What the scroll area and its bar normally do with the mouse, restored when the list is unlocked.
    private Control.MouseFilterEnum _scrollMouseFilter;
    private Control.MouseFilterEnum _scrollBarMouseFilter;
    private StickPressTracker _stickPresses = new StickPressTracker();

    public TournamentSave ChosenSave { get; private set; } = null;

    // Waits for the players to choose a save to load, or leave. No input is accepted until this is called.
    // Returns false if they left.
    public async Task<bool> WaitUntilFinished()
    {
        _state = LoadState.ChoosingSave;
        Variant[] returnValues = await ToSignal(this, SignalName.LoadFinished);
        return returnValues[0].AsBool();
    }

    // Makes the menu tall enough for its saves, up to a limit. The list takes up whatever the back button doesn't.
    private void FitHeightToSaves()
    {
        float listHeight = _saveList.GetParent<Control>().GetCombinedMinimumSize().Y;
        // The bottom of the list is anchored to the bottom of the menu.
        float heightBelowList = -_scroll.OffsetBottom;
        CustomMinimumSize = new Vector2(CustomMinimumSize.X, Mathf.Clamp(listHeight, _minListHeight, _maxListHeight) + heightBelowList);
    }

    // Shows what players see for a save: who's in it, then when it was last played and how far along it is.
    // The names go in the label's Names child, in each player's colors. The label's own first line is left
    // blank under them, so its highlight only recolors the second line.
    private void ShowSave(MenuOptionLabel label, TournamentSave save)
    {
        string progress = save.IsFinished ? "Finished" : $"Match {save.NextMatchIndex + 1} of {save.Matches.Count}";
        label.Text = $"\n{save.SavedAt:MMM d, h:mm tt}  -  {progress}";

        List<PlayerSave> players = save.GetRealPlayers().ToList();
        IEnumerable<string> styledNames = players.Select(player =>
        {
            EmployeeColor color = Array.Find(GameManager.EmployeeColors, candidate => candidate.ResourcePath == player.Color);
            return color != null ? color.StyleNameBBCode(player.PlayerName) : player.PlayerName.Replace("[", "[lb]");
        });
        RichTextLabel names = label.GetNode<RichTextLabel>("Names");
        names.Text = "[center]" + string.Join(", ", styledNames) + "[/center]";

        // Shrink the names if they're too wide for the label. Starts from the template's size, since a label
        // that was shrunk before would otherwise stay shrunk.
        RichTextLabel templateNames = _saveTemplate.GetNode<RichTextLabel>("Names");
        int fontSize = templateNames.GetThemeFontSize("normal_font_size");
        string plainNames = string.Join(", ", players.Select(player => player.PlayerName));
        float width = templateNames.GetThemeFont("normal_font").GetStringSize(plainNames, fontSize: fontSize).X;
        float maxWidth = _saveTemplate.CustomMinimumSize.X;
        if (width > maxWidth)
        {
            fontSize = Mathf.Max(1, Mathf.FloorToInt(fontSize * maxWidth / width));
        }
        names.AddThemeFontSizeOverride("normal_font_size", fontSize);
    }

    private static void SetAlpha(CanvasItem item, float alpha)
    {
        Color modulate = item.Modulate;
        modulate.A = alpha;
        item.Modulate = modulate;
    }

    // Where the label's top-left corner is before scaling, relative to this menu. This is what position is set from.
    // GlobalPosition can't be used, since reading it includes scaling around the pivot, but setting it doesn't.
    private Vector2 GetUnscaledPosition(Control label)
    {
        return label.GlobalPosition - GlobalPosition + label.PivotOffset * (label.Scale - Vector2.One);
    }

    private bool IsBackSelected => _selectedIndex == _saveLabels.Count;

    // Highlights a save, or the back button if the index is one past the last save.
    private void HighlightSave(int index)
    {
        _selectedIndex = index;
        for (int i = 0; i < _saveLabels.Count; i++)
        {
            _saveLabels[i].SetHighlighted(i == index);
        }
        _backLabel.SetHighlighted(IsBackSelected);
        // The back button is outside the scroll area, so the list stays where it is.
        if (IsBackSelected == false)
        {
            ScrollToSave(_saveLabels[index]);
        }
    }

    // Scrolls just enough to show the save along with the list's top and bottom margins around it,
    // so its highlight and outline aren't clipped. The first and last saves go all the way to each end.
    private void ScrollToSave(MenuOptionLabel label)
    {
        // The list's position and size inside the scroll area, which includes its margins.
        Control content = _saveList.GetParent<Control>();
        float topMargin = _saveList.Position.Y;
        float bottomMargin = content.Size.Y - _saveList.Position.Y - _saveList.Size.Y;
        float top = _saveList.Position.Y + label.Position.Y - topMargin;
        float bottom = _saveList.Position.Y + label.Position.Y + label.Size.Y + bottomMargin;

        float scroll = _scroll.ScrollVertical;
        if (top < scroll)
        {
            scroll = top;
        }
        else if (bottom > scroll + _scroll.Size.Y)
        {
            scroll = bottom - _scroll.Size.Y;
        }
        _scroll.ScrollVertical = Mathf.RoundToInt(scroll);
    }

    // Stops the mouse from scrolling the list, so a save moved aside can go back to the same place.
    // Disabling the scroll mode can't be used for this, since it makes the scroll area grow to fit every save.
    private void SetScrollLocked(bool locked)
    {
        _scroll.MouseFilter = locked ? Control.MouseFilterEnum.Ignore : _scrollMouseFilter;
        _scroll.GetVScrollBar().MouseFilter = locked ? Control.MouseFilterEnum.Ignore : _scrollBarMouseFilter;
    }

    private void HighlightAction(SaveAction action)
    {
        _selectedAction = action;
        for (int i = 0; i < _actionLabels.Length; i++)
        {
            _actionLabels[i].SetHighlighted(i == (int)action);
        }
    }

    private void HighlightDeleteChoice(bool yes)
    {
        _deleteYesHighlighted = yes;
        _deleteConfirmLabels[0].SetHighlighted(yes);
        _deleteConfirmLabels[1].SetHighlighted(yes == false);
    }

    // These highlight what the player moved to, with a sound if it's different from what was highlighted.
    private void HoverSave(int index)
    {
        if (index != _selectedIndex)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll, ignoreMute: true);
        }
        HighlightSave(index);
    }

    private void HoverAction(SaveAction action)
    {
        if (action != _selectedAction)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll, ignoreMute: true);
        }
        HighlightAction(action);
    }

    private void HoverDeleteChoice(bool yes)
    {
        if (yes != _deleteYesHighlighted)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll, ignoreMute: true);
        }
        HighlightDeleteChoice(yes);
    }

    // Expects -1 for up (or left) and 1 for down (or right).
    private void MoveSelection(int direction)
    {
        if (_state == LoadState.ChoosingSave)
        {
            // The saves and the back button below them wrap around both ways.
            // Selecting the first or last save scrolls the list all the way to that end.
            int optionCount = _saveLabels.Count + 1;
            HoverSave((_selectedIndex + direction + optionCount) % optionCount);
        }
        else if (_state == LoadState.ChoosingAction)
        {
            HoverAction((SaveAction)Mathf.Clamp((int)_selectedAction + direction, 0, _actionLabels.Length - 1));
        }
        // Yes is on the left, and no is on the right.
        else if (_state == LoadState.ConfirmingDelete)
        {
            HoverDeleteChoice(direction < 0);
        }
    }

    private void Confirm()
    {
        if (_state == LoadState.ChoosingSave)
        {
            if (IsBackSelected)
            {
                Back();
            }
            else
            {
                OpenSave(_selectedIndex);
            }
        }
        else if (_state == LoadState.ChoosingAction)
        {
            ConfirmAction();
        }
        else if (_state == LoadState.ConfirmingDelete)
        {
            ConfirmDelete(_deleteYesHighlighted);
        }
    }

    private void Back()
    {
        if (_state == LoadState.ChoosingSave)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect, ignoreMute: true);
            OTMLogger.Instance.Info(this, "Leaving tournament loading.");
            _state = LoadState.Finished;
            EmitSignal(SignalName.LoadFinished, false);
        }
        else if (_state == LoadState.ChoosingAction)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect, ignoreMute: true);
            CloseSave();
        }
        else if (_state == LoadState.ConfirmingDelete)
        {
            ConfirmDelete(false);
        }
    }

    private void ConfirmAction()
    {
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect, ignoreMute: true);
        if (_selectedAction == SaveAction.Back)
        {
            CloseSave();
            return;
        }

        if (_selectedAction == SaveAction.Load)
        {
            ChosenSave = _saves[_selectedIndex];
            OTMLogger.Instance.Info(this, $"Loading tournament {ChosenSave.Id}.");
            _state = LoadState.Finished;
            EmitSignal(SignalName.LoadFinished, true);
        }
        else
        {
            OpenDeleteConfirm();
        }
    }

    // Swaps the actions for the delete confirmation. No is highlighted first, so a quick double press doesn't delete.
    private async void OpenDeleteConfirm()
    {
        _state = LoadState.Animating;
        await FadeActions(0.0f);

        HighlightDeleteChoice(false);
        _deleteConfirm.Visible = true;
        await FadeDeleteConfirm(1.0f);
        _state = LoadState.ConfirmingDelete;
    }

    private async void ConfirmDelete(bool yes)
    {
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect, ignoreMute: true);
        if (yes)
        {
            DeleteSave();
            return;
        }

        // Swap back to the actions, with delete still highlighted.
        _state = LoadState.Animating;
        await FadeDeleteConfirm(0.0f);
        _deleteConfirm.Visible = false;
        await FadeActions(1.0f);
        _state = LoadState.ChoosingAction;
    }

    // Fades out every other save and moves the chosen one aside, then fades in what can be done with it.
    private async void OpenSave(int index)
    {
        _state = LoadState.Animating;
        _selectedIndex = index;
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect, ignoreMute: true);
        SetScrollLocked(true);

        MenuOptionLabel original = _saveLabels[index];
        _chosenCopy = (MenuOptionLabel)_saveTemplate.Duplicate();
        ShowSave(_chosenCopy, _saves[index]);
        _chosenCopy.Visible = true;
        _chosenCopy.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(_chosenCopy);
        _chosenCopy.Size = original.Size;
        _chosenCopy.Position = GetUnscaledPosition(original);
        _chosenCopy.SetHighlighted(true, true);
        SetAlpha(original, 0.0f);

        // Saves are already narrow enough to sit beside the actions, so only the position changes.
        Tween moveTween = CreateTween().SetIgnoreTimeScale(true).SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        moveTween.TweenProperty(_chosenCopy, "position", new Vector2(_chosenSaveCenterX, Size.Y / 2.0f) - original.Size / 2.0f, _transitionDuration);
        foreach (MenuOptionLabel label in _saveLabels)
        {
            if (label != original)
            {
                moveTween.TweenProperty(label, "modulate:a", 0.0f, _transitionDuration);
            }
        }
        moveTween.TweenProperty(_backLabel, "modulate:a", 0.0f, _transitionDuration);
        moveTween.TweenProperty(_scroll.GetVScrollBar(), "modulate:a", 0.0f, _transitionDuration);
        await ToSignal(moveTween, Tween.SignalName.Finished);

        HighlightAction(SaveAction.Load);
        await FadeActions(1.0f);
        _state = LoadState.ChoosingAction;
    }

    // Undoes OpenSave, returning the chosen save to its place in the list.
    private async void CloseSave()
    {
        _state = LoadState.Animating;
        await FadeActions(0.0f);

        MenuOptionLabel original = _saveLabels[_selectedIndex];
        Tween moveTween = CreateTween().SetIgnoreTimeScale(true).SetParallel(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        moveTween.TweenProperty(_chosenCopy, "position", GetUnscaledPosition(original), _transitionDuration);
        foreach (MenuOptionLabel label in _saveLabels)
        {
            if (label != original)
            {
                moveTween.TweenProperty(label, "modulate:a", 1.0f, _transitionDuration);
            }
        }
        moveTween.TweenProperty(_backLabel, "modulate:a", 1.0f, _transitionDuration);
        moveTween.TweenProperty(_scroll.GetVScrollBar(), "modulate:a", 1.0f, _transitionDuration);
        await ToSignal(moveTween, Tween.SignalName.Finished);

        SetAlpha(original, 1.0f);
        FreeChosenCopy();
        SetScrollLocked(false);
        _state = LoadState.ChoosingSave;
    }

    // Deletes the chosen save, then goes back to the list without it, or leaves if it was the last one.
    private async void DeleteSave()
    {
        _state = LoadState.Animating;
        TournamentSave save = _saves[_selectedIndex];
        if (OTMSaveData.Instance.DeleteTournament(save) == false)
        {
            // It's still on disk, so it stays in the list.
            await FadeDeleteConfirm(0.0f);
            _deleteConfirm.Visible = false;
            CloseSave();
            return;
        }

        Tween fadeTween = CreateTween().SetIgnoreTimeScale(true).SetParallel(true);
        fadeTween.TweenProperty(_deleteConfirm, "modulate:a", 0.0f, _transitionDuration);
        fadeTween.TweenProperty(_chosenCopy, "modulate:a", 0.0f, _transitionDuration);
        await ToSignal(fadeTween, Tween.SignalName.Finished);
        _deleteConfirm.Visible = false;
        FreeChosenCopy();

        MenuOptionLabel original = _saveLabels[_selectedIndex];
        _saves.RemoveAt(_selectedIndex);
        _saveLabels.RemoveAt(_selectedIndex);
        _saveList.RemoveChild(original);
        original.QueueFree();

        if (_saves.Count == 0)
        {
            OTMLogger.Instance.Info(this, "The last saved tournament was deleted.");
            _state = LoadState.Finished;
            EmitSignal(SignalName.LoadFinished, false);
            return;
        }

        SetScrollLocked(false);
        // Let the list rearrange without the deleted save, so the highlight scrolls to the right place.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        HighlightSave(Mathf.Min(_selectedIndex, _saveLabels.Count - 1));

        Tween showTween = CreateTween().SetIgnoreTimeScale(true).SetParallel(true);
        foreach (MenuOptionLabel label in _saveLabels)
        {
            showTween.TweenProperty(label, "modulate:a", 1.0f, _transitionDuration);
        }
        showTween.TweenProperty(_backLabel, "modulate:a", 1.0f, _transitionDuration);
        showTween.TweenProperty(_scroll.GetVScrollBar(), "modulate:a", 1.0f, _transitionDuration);
        await ToSignal(showTween, Tween.SignalName.Finished);
        _state = LoadState.ChoosingSave;
    }

    private async Task FadeActions(float alpha)
    {
        Tween tween = CreateTween().SetIgnoreTimeScale(true);
        tween.TweenProperty(_actions, "modulate:a", alpha, _transitionDuration);
        await ToSignal(tween, Tween.SignalName.Finished);
    }

    private async Task FadeDeleteConfirm(float alpha)
    {
        Tween tween = CreateTween().SetIgnoreTimeScale(true);
        tween.TweenProperty(_deleteConfirm, "modulate:a", alpha, _transitionDuration);
        await ToSignal(tween, Tween.SignalName.Finished);
    }

    private void FreeChosenCopy()
    {
        _chosenCopy?.QueueFree();
        _chosenCopy = null;
    }

    public override void _Ready()
    {
        base._Ready();

        _saveTemplate.Visible = false;
        SetAlpha(_actions, 0.0f);
        // Hidden while not in use, since it sits on top of the actions and would take their mouse input.
        SetAlpha(_deleteConfirm, 0.0f);
        _deleteConfirm.Visible = false;
        _scrollMouseFilter = _scroll.MouseFilter;
        _scrollBarMouseFilter = _scroll.GetVScrollBar().MouseFilter;
        _saves = OTMSaveData.Instance.GetTournamentSaves();
        _emptyLabel.Visible = _saves.Count == 0;

        foreach (TournamentSave save in _saves)
        {
            MenuOptionLabel label = (MenuOptionLabel)_saveTemplate.Duplicate();
            ShowSave(label, save);
            label.Visible = true;
            _saveList.AddChild(label);
            _saveLabels.Add(label);

            // Looked up by label, since deleting saves shifts everything after them.
            label.MouseEntered += () => OnSaveMouseEntered(label);
            label.GuiInput += (InputEvent @event) => OnSaveGuiInput(label, @event);
        }

        FitHeightToSaves();

        // With no saves, this is the back button.
        HighlightSave(0);
        _backLabel.MouseEntered += OnBackMouseEntered;
        _backLabel.GuiInput += OnBackGuiInput;

        for (int i = 0; i < _actionLabels.Length; i++)
        {
            SaveAction action = (SaveAction)i;
            MenuOptionLabel label = _actionLabels[i];
            label.MouseEntered += () => OnActionMouseEntered(action);
            label.GuiInput += (InputEvent @event) => OnActionGuiInput(label, action, @event);
        }

        for (int i = 0; i < _deleteConfirmLabels.Length; i++)
        {
            bool yes = i == 0;
            MenuOptionLabel label = _deleteConfirmLabels[i];
            label.MouseEntered += () => OnDeleteConfirmMouseEntered(yes);
            label.GuiInput += (InputEvent @event) => OnDeleteConfirmGuiInput(label, yes, @event);
        }
    }

    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        // Mouse input is handled by each label.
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
        if (action == Settings.InputAction.MOVE_AXIS || action == Settings.InputAction.VERTICAL_AXIS)
        {
            HandleMoveAxis(@event as InputEventJoypadMotion);
            return;
        }

        // Only accept initial presses (no releases or holds).
        if (@event.IsPressed() == false || @event.IsEcho())
        {
            return;
        }

        // Everything is stacked, but left and right work too, like the other menus.
        if (action == Settings.InputAction.MOVE_LEFT || action == Settings.InputAction.UP_INPUT)
        {
            MoveSelection(-1);
        }
        else if (action == Settings.InputAction.MOVE_RIGHT || action == Settings.InputAction.DOWN_INPUT)
        {
            MoveSelection(1);
        }
        else if (action == Settings.InputAction.JUMP || action == Settings.InputAction.CONFIRM)
        {
            // Eat the press so it doesn't also reach the next screen.
            GetViewport().SetInputAsHandled();
            Confirm();
        }
        else if (action == Settings.InputAction.BACK)
        {
            GetViewport().SetInputAsHandled();
            Back();
        }
    }

    private void HandleMoveAxis(InputEventJoypadMotion motion)
    {
        int direction = _stickPresses.GetPress(motion);
        if (direction != 0)
        {
            MoveSelection(direction);
        }
    }

    private void OnSaveMouseEntered(MenuOptionLabel label)
    {
        if (_state == LoadState.ChoosingSave)
        {
            HoverSave(_saveLabels.IndexOf(label));
        }
    }

    private void OnSaveGuiInput(MenuOptionLabel label, InputEvent @event)
    {
        if (_state != LoadState.ChoosingSave)
        {
            return;
        }

        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            label.AcceptEvent();
            OpenSave(_saveLabels.IndexOf(label));
        }
    }

    private void OnBackMouseEntered()
    {
        if (_state == LoadState.ChoosingSave)
        {
            HoverSave(_saveLabels.Count);
        }
    }

    private void OnBackGuiInput(InputEvent @event)
    {
        if (_state != LoadState.ChoosingSave)
        {
            return;
        }

        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            _backLabel.AcceptEvent();
            Back();
        }
    }

    private void OnActionMouseEntered(SaveAction action)
    {
        if (_state == LoadState.ChoosingAction)
        {
            HoverAction(action);
        }
    }

    private void OnActionGuiInput(MenuOptionLabel label, SaveAction action, InputEvent @event)
    {
        if (_state != LoadState.ChoosingAction)
        {
            return;
        }

        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            label.AcceptEvent();
            HighlightAction(action);
            ConfirmAction();
        }
    }

    private void OnDeleteConfirmMouseEntered(bool yes)
    {
        if (_state == LoadState.ConfirmingDelete)
        {
            HoverDeleteChoice(yes);
        }
    }

    private void OnDeleteConfirmGuiInput(MenuOptionLabel label, bool yes, InputEvent @event)
    {
        if (_state != LoadState.ConfirmingDelete)
        {
            return;
        }

        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            label.AcceptEvent();
            HighlightDeleteChoice(yes);
            ConfirmDelete(yes);
        }
    }
}
