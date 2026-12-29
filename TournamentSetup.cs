using Godot;
using System;
using System.Collections.Generic;

// Lets players join a tournament one at a time by entering a name, then choosing a sprite and a color.
// Players who have joined can be edited or removed.
public partial class TournamentSetup : Node2D
{
    public enum SetupOption
    {
        AddPlayer,
        EditPlayer,
        RemovePlayer,
        StartTournament,
        ExitTournament,
    }

    private enum SetupState
    {
        // Waiting for a button to be pressed.
        Idle,
        // Choosing who to edit or remove, depending on the selected option.
        ChoosingPlayer,
        EnteringName,
        SelectingSprite,
        SelectingColor,
        // Choosing whether to keep the finished character.
        Confirming,
        // Leaving the scene, so no more input is accepted.
        Exiting,
    }

    private const float SELECTOR_TWEEN_DURATION = 0.25f;
    private const float LINEUP_TWEEN_DURATION = 0.25f;
    // Space kept between the names of neighboring players.
    private const float LINEUP_NAME_GAP = 16.0f;
    // Nodes can't be scaled to exactly zero without breaking their transform.
    private static readonly Vector2 HIDDEN_SCALE = new Vector2(0.00001f, 0.00001f);
    private static readonly Color DISABLED_MODULATE = new Color(1.0f, 1.0f, 1.0f, 0.35f);

    // Started is false if the players chose to exit instead.
    [Signal]
    public delegate void SetupFinishedEventHandler(bool started);

    // Ordered to match SetupOption.
    [Export]
    private MenuOptionLabel[] _optionLabels = new MenuOptionLabel[5];
    // Holds the name prompt, text box and error message.
    [Export]
    private Control _nameEntry;
    [Export]
    private LineEdit _nameEdit;
    // Says why a name was refused. Always takes up space, so the text box doesn't move when it's filled in.
    [Export]
    private Label _nameError;
    [Export]
    private SpriteSelector _spriteSelector;
    [Export]
    private ColorSelector _colorSelector;
    // Shows the finished character next to yes and no buttons. Shown and hidden the same way as the selectors.
    [Export]
    private Node2D _confirmation;
    [Export]
    private Sprite2D _previewSprite;
    [Export]
    private Label _previewName;
    // Yes, then no.
    [Export]
    private MenuOptionLabel[] _confirmLabels = new MenuOptionLabel[2];
    // Where the first player stands.
    [Export]
    private Node2D _lineupStart;
    // The furthest right a player can stand.
    [Export]
    private Node2D _lineupEnd;
    // Distance between players. They stand closer together once they no longer fit.
    [Export]
    private float _lineupSpacing = 200.0f;

    private PackedScene _scientistScene = GD.Load<PackedScene>("res://entities/scientist/scientist.tscn");
    // In the order they joined.
    private List<Scientist> _players = new List<Scientist>();
    private SetupState _state = SetupState.Idle;
    private SetupOption _selectedOption = SetupOption.AddPlayer;
    // The player highlighted to be edited or removed. Null when adding a new player.
    private Scientist _chosenPlayer = null;
    // Choices made so far for the player being added or edited. Only applied once they're all confirmed.
    private EmployeeData _draftEmployee = null;
    private Vector2 _selectorScale;
    private Tween _spriteSelectorTween = null;
    private Tween _colorSelectorTween = null;
    private Tween _confirmationTween = null;
    // Which confirmation button is highlighted.
    private bool _confirmYesHighlighted = true;
    private Tween _lineupTween = null;
    // Length of the name in the text box, so typing a character can be told apart from deleting one.
    private int _nameLength = 0;
    private StickPressTracker _stickPresses = new StickPressTracker();

    // Returns the data of everyone who has joined, in the order they joined.
    public List<EmployeeData> GetPlayers()
    {
        return _players.ConvertAll(player => player.HeldEmployeeData);
    }

    // The button highlighted when the current one can't be used. Adding is disabled once the tournament is full,
    // and then there's always someone to start with.
    private SetupOption GetDefaultOption()
    {
        return IsOptionEnabled(SetupOption.AddPlayer) ? SetupOption.AddPlayer : SetupOption.StartTournament;
    }

    private void HighlightOption(SetupOption option)
    {
        _selectedOption = option;
        for (int i = 0; i < _optionLabels.Length; i++)
        {
            _optionLabels[i].SetHighlighted(i == (int)option);
        }
    }

    // Highlights an option the player moved to, with a sound if it's a different one.
    private void HoverOption(SetupOption option)
    {
        if (option != _selectedOption)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll);
        }
        HighlightOption(option);
    }

    private void HoverConfirmChoice(bool yes)
    {
        if (yes != _confirmYesHighlighted)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll);
        }
        HighlightConfirmChoice(yes);
    }

    // Editing, removing and starting all need at least one player. Adding needs room for one more.
    private bool IsOptionEnabled(SetupOption option)
    {
        switch (option)
        {
            case SetupOption.AddPlayer:
                return _players.Count < TournamentData.PLAYER_COUNT;
            case SetupOption.EditPlayer:
            case SetupOption.RemovePlayer:
            case SetupOption.StartTournament:
                return _players.Count > 0;
            default:
                return true;
        }
    }

    // Fades out buttons that can't be used. Should be called whenever players join or leave.
    private void UpdateOptionsEnabled()
    {
        for (int i = 0; i < _optionLabels.Length; i++)
        {
            _optionLabels[i].Modulate = IsOptionEnabled((SetupOption)i) ? Colors.White : DISABLED_MODULATE;
        }

        // The highlight can't stay on a button that was just disabled.
        if (_state == SetupState.Idle && IsOptionEnabled(_selectedOption) == false)
        {
            HighlightOption(GetDefaultOption());
        }
    }

    private void ClearHighlight()
    {
        foreach (MenuOptionLabel label in _optionLabels)
        {
            label.SetHighlighted(false);
        }
    }

    private void ConfirmOption()
    {
        if (IsOptionEnabled(_selectedOption) == false)
        {
            return;
        }

        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        switch (_selectedOption)
        {
            case SetupOption.AddPlayer:
                StartAddingPlayer();
                break;
            case SetupOption.EditPlayer:
            case SetupOption.RemovePlayer:
                StartChoosingPlayer();
                break;
            case SetupOption.StartTournament:
                StartTournament();
                break;
            case SetupOption.ExitTournament:
                ExitTournament();
                break;
        }
    }

    private void StartTournament()
    {
        OTMLogger.Instance.Info(this, $"Starting tournament with {_players.Count} players.");
        _state = SetupState.Exiting;
        EmitSignal(SignalName.SetupFinished, true);
    }

    private void ExitTournament()
    {
        OTMLogger.Instance.Info(this, "Exiting tournament.");
        _state = SetupState.Exiting;
        EmitSignal(SignalName.SetupFinished, false);
    }

    private void StartAddingPlayer()
    {
        if (_players.Count >= TournamentData.PLAYER_COUNT)
        {
            OTMLogger.Instance.Info(this, "The tournament is full.");
            return;
        }

        OTMLogger.Instance.Info(this, "Adding player.");

        // Starts with a random sprite and color that nobody else has.
        EmployeeData draft = new EmployeeData();
        CompressedTexture2D[] freeTextures = GetFreeTextures();
        draft.EmployeeTexture = freeTextures[GD.RandRange(0, freeTextures.Length - 1)];
        EmployeeColor[] freeColors = GetFreeColors(draft.EmployeeTexture);
        draft.EmpColor = freeColors[GD.RandRange(0, freeColors.Length - 1)];
        StartCustomizing(draft);
    }

    private void StartChoosingPlayer()
    {
        if (_players.Count == 0)
        {
            OTMLogger.Instance.Info(this, "There are no players to choose from.");
            return;
        }

        ClearHighlight();
        _state = SetupState.ChoosingPlayer;
        // Start in the middle of the line.
        ChoosePlayer(_players[(_players.Count - 1) / 2]);
    }

    // Moves the highlight to the given player, or removes it if null.
    private void ChoosePlayer(Scientist player)
    {
        if (player == _chosenPlayer)
        {
            return;
        }

        _chosenPlayer?.SetHighlighted(false);
        _chosenPlayer = player;
        _chosenPlayer?.SetHighlighted(true);
    }

    private void ConfirmPlayer()
    {
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        if (_selectedOption == SetupOption.RemovePlayer)
        {
            RemoveChosenPlayer();
        }
        else
        {
            StartEditingChosenPlayer();
        }
    }

    private void StartEditingChosenPlayer()
    {
        OTMLogger.Instance.Info(this, $"Editing player {_chosenPlayer.HeldEmployeeData.PlayerName}.");

        // Work on a copy, so backing out leaves the player as they were.
        EmployeeData draft = new EmployeeData();
        draft.PlayerName = _chosenPlayer.HeldEmployeeData.PlayerName;
        draft.EmployeeTexture = _chosenPlayer.HeldEmployeeData.EmployeeTexture;
        draft.EmpColor = _chosenPlayer.HeldEmployeeData.EmpColor;
        StartCustomizing(draft);
    }

    private void RemoveChosenPlayer()
    {
        Scientist player = _chosenPlayer;
        OTMLogger.Instance.Info(this, $"Removing player {player.HeldEmployeeData.PlayerName}.");

        ReturnToOptions();

        _players.Remove(player);
        // Employee data isn't in the tree, so it must be freed by hand.
        player.HeldEmployeeData.Free();
        player.QueueFree();
        ArrangeLineup();
        UpdateOptionsEnabled();
    }

    // Gives control back to the buttons, with the last one used still highlighted.
    private void ReturnToOptions()
    {
        ChoosePlayer(null);
        _state = SetupState.Idle;
        HighlightOption(IsOptionEnabled(_selectedOption) ? _selectedOption : GetDefaultOption());
    }

    // Goes through choosing a name, sprite and color, starting from the given data.
    private void StartCustomizing(EmployeeData draft)
    {
        // The buttons can't be used until this is finished or backed out of.
        ClearHighlight();

        _draftEmployee = draft;
        // Sprites that are taken in every color can't be chosen.
        _spriteSelector.SetTextures(GetFreeTextures());
        _spriteSelector.SetColor(_draftEmployee.EmpColor);
        _spriteSelector.SetTexture(_draftEmployee.EmployeeTexture);

        _nameEdit.Text = _draftEmployee.PlayerName;
        _nameLength = _nameEdit.Text.Length;
        ShowNameEntry();
    }

    private void ShowNameEntry()
    {
        _state = SetupState.EnteringName;
        _nameError.Text = "";
        _nameEntry.Visible = true;
        _nameEdit.GrabFocus();
        // Focus alone doesn't always start text editing.
        _nameEdit.Edit();
        _nameEdit.CaretColumn = _nameEdit.Text.Length;
    }

    private void HideNameEntry()
    {
        _nameEdit.ReleaseFocus();
        _nameEntry.Visible = false;
    }

    // Whether another player already has the given sprite and color together.
    // The player being edited doesn't count, so they can keep their own.
    private bool IsLookTaken(CompressedTexture2D texture, EmployeeColor color)
    {
        return _players.Exists(player => player != _chosenPlayer
            && player.HeldEmployeeData.EmployeeTexture == texture
            && player.HeldEmployeeData.EmpColor == color);
    }

    // The colors nobody else has with the given sprite.
    private EmployeeColor[] GetFreeColors(CompressedTexture2D texture)
    {
        return Array.FindAll(GameManager.EmployeeColors, color => IsLookTaken(texture, color) == false);
    }

    // The sprites that still have a color nobody else has with them.
    // There are more combinations than players, so there's always at least one.
    private CompressedTexture2D[] GetFreeTextures()
    {
        return Array.FindAll(GameManager.EmployeeTextures, texture => GetFreeColors(texture).Length > 0);
    }

    // Returns an empty string if the name can be used. Expects surrounding whitespace to already be removed.
    private string GetNameError(string playerName)
    {
        if (playerName.Length == 0)
        {
            return "Name can't be empty";
        }

        // A player being edited can keep their own name.
        // Names that only differ by capitalization are too easy to mix up.
        if (_players.Exists(player => player != _chosenPlayer && player.HeldEmployeeData.PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase)))
        {
            return "Name is already taken";
        }

        return "";
    }

    private void OnNameTextChanged(string newText)
    {
        _nameError.Text = "";

        if (newText.Length > _nameLength)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Typing);
        }
        else if (newText.Length < _nameLength)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.TypingDelete);
        }
        _nameLength = newText.Length;
    }

    private void OnNameSubmitted(string text)
    {
        if (_state != SetupState.EnteringName)
        {
            return;
        }

        string playerName = text.Trim();
        string error = GetNameError(playerName);
        if (error.Length > 0)
        {
            // Keep waiting for a valid name.
            _nameError.Text = error;
            return;
        }

        _draftEmployee.PlayerName = playerName;
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);

        HideNameEntry();
        TweenSelectorScale(_spriteSelector, ref _spriteSelectorTween, _selectorScale);

        _state = SetupState.SelectingSprite;
    }

    private void ConfirmSprite()
    {
        _spriteSelector.CancelQueuedScroll();
        _draftEmployee.EmployeeTexture = _spriteSelector.GetSelectedTexture();
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);

        // Colors that someone else already has with this sprite can't be chosen.
        // Start from the color chosen before if it's still free.
        EmployeeColor[] freeColors = GetFreeColors(_draftEmployee.EmployeeTexture);
        _colorSelector.SetColors(freeColors);
        _colorSelector.SetSprite(_draftEmployee.EmployeeTexture);
        _colorSelector.SetColor(Array.IndexOf(freeColors, _draftEmployee.EmpColor) != -1 ? _draftEmployee.EmpColor : freeColors[0]);
        // The color selector takes the sprite selector's place.
        TweenSelectorScale(_spriteSelector, ref _spriteSelectorTween, HIDDEN_SCALE);
        TweenSelectorScale(_colorSelector, ref _colorSelectorTween, _selectorScale);

        _state = SetupState.SelectingColor;
    }

    private void ConfirmColor()
    {
        _colorSelector.CancelQueuedScroll();
        _draftEmployee.EmpColor = _colorSelector.GetSelectedColor();
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);

        TweenSelectorScale(_colorSelector, ref _colorSelectorTween, HIDDEN_SCALE);
        ShowConfirmation();
    }

    // Shows the finished character, and asks whether to keep it.
    private void ShowConfirmation()
    {
        _previewName.Text = _draftEmployee.PlayerName;
        _draftEmployee.EmpColor.StyleName(_previewName);
        _previewSprite.Texture = _draftEmployee.EmployeeTexture;
        ShaderMaterial material = _previewSprite.Material as ShaderMaterial;
        material.SetShaderParameter("primary", _draftEmployee.EmpColor.PrimaryColor);
        material.SetShaderParameter("secondary", _draftEmployee.EmpColor.SecondaryColor);
        material.SetShaderParameter("tertiary", _draftEmployee.EmpColor.TertiaryColor);

        HighlightConfirmChoice(true);
        TweenSelectorScale(_confirmation, ref _confirmationTween, Vector2.One);

        _state = SetupState.Confirming;
    }

    private void HighlightConfirmChoice(bool yes)
    {
        _confirmYesHighlighted = yes;
        _confirmLabels[0].SetHighlighted(yes);
        _confirmLabels[1].SetHighlighted(yes == false);
    }

    private void ConfirmChoice()
    {
        if (_confirmYesHighlighted)
        {
            FinishCustomizing();
        }
        else
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
            CancelConfirmation();
        }
    }

    // Adds the new player, or applies the changes to the one being edited.
    private void FinishCustomizing()
    {
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        TweenSelectorScale(_confirmation, ref _confirmationTween, HIDDEN_SCALE);

        if (_chosenPlayer == null)
        {
            // The new player keeps the draft as their data.
            AddPlayerToLineup(_draftEmployee);
        }
        else
        {
            _chosenPlayer.UpdateName(_draftEmployee.PlayerName);
            _chosenPlayer.UpdateSprite(_draftEmployee.EmployeeTexture);
            _chosenPlayer.UpdateColor(_draftEmployee.EmpColor);
            _draftEmployee.Free();
            // The new name may need a different size to fit.
            ArrangeLineup();
        }
        _draftEmployee = null;

        ReturnToOptions();
    }

    // Returns to the buttons when adding a player, or to choosing a player when editing one. Nothing is saved.
    private void CancelName()
    {
        OTMLogger.Instance.Info(this, "Cancelled customizing player.");

        HideNameEntry();

        // Employee data isn't in the tree, so it must be freed by hand.
        _draftEmployee.Free();
        _draftEmployee = null;

        if (_chosenPlayer == null)
        {
            ReturnToOptions();
        }
        else
        {
            _state = SetupState.ChoosingPlayer;
        }
    }

    // Returns to choosing a color, which is still showing the one that was chosen.
    private void CancelConfirmation()
    {
        TweenSelectorScale(_confirmation, ref _confirmationTween, HIDDEN_SCALE);
        TweenSelectorScale(_colorSelector, ref _colorSelectorTween, _selectorScale);

        _state = SetupState.SelectingColor;
    }

    // Returns to entering a name, which still has the one that was entered.
    private void CancelSprite()
    {
        _spriteSelector.CancelQueuedScroll();
        TweenSelectorScale(_spriteSelector, ref _spriteSelectorTween, HIDDEN_SCALE);

        ShowNameEntry();
    }

    // Returns to choosing a sprite, which is still showing the one that was chosen.
    // The color they were looking at is kept, and shown on the sprites.
    private void CancelColor()
    {
        _colorSelector.CancelQueuedScroll();
        _draftEmployee.EmpColor = _colorSelector.GetSelectedColor();
        _spriteSelector.SetColor(_draftEmployee.EmpColor);
        TweenSelectorScale(_colorSelector, ref _colorSelectorTween, HIDDEN_SCALE);
        TweenSelectorScale(_spriteSelector, ref _spriteSelectorTween, _selectorScale);

        _state = SetupState.SelectingSprite;
    }

    private void AddPlayerToLineup(EmployeeData data)
    {
        Scientist player = _scientistScene.Instantiate<Scientist>();
        player.InitializeScientist(data, new Godot.Collections.Dictionary<MatchData.MatchModifier, int>());
        // These characters are only for show, so nothing should control them.
        player.TryGetController()?.Free();
        AddChild(player);
        player.Freeze();
        _players.Add(player);
        UpdateOptionsEnabled();

        // New players appear in place. Existing ones only move if the line had to tighten to fit the new one.
        player.Position = GetLineupPosition(_players.Count - 1);
        ArrangeLineup();

        OTMLogger.Instance.Info(this, $"Player {_players.Count} joined.");
    }

    // Moves everyone to their place in line and fits their names to the space between them.
    private void ArrangeLineup()
    {
        _lineupTween?.Kill();
        _lineupTween = null;
        if (_players.Count == 0)
        {
            return;
        }

        _lineupTween = CreateTween().SetParallel(true);
        for (int i = 0; i < _players.Count; i++)
        {
            _lineupTween.TweenProperty(_players[i], "position", GetLineupPosition(i), LINEUP_TWEEN_DURATION);
            _players[i].SetNameMaxWidth(GetLineupSpacing() - LINEUP_NAME_GAP);
        }
    }

    private float GetLineupSpacing()
    {
        float spacing = _lineupSpacing;
        if (_players.Count > 1)
        {
            float availableWidth = _lineupEnd.Position.X - _lineupStart.Position.X;
            spacing = Mathf.Min(spacing, availableWidth / (_players.Count - 1));
        }
        return spacing;
    }

    private Vector2 GetLineupPosition(int index)
    {
        return _lineupStart.Position + new Vector2(GetLineupSpacing() * index, 0.0f);
    }

    private void TweenSelectorScale(Node2D selector, ref Tween tween, Vector2 targetScale)
    {
        // A quick player can reopen a selector before it has finished closing.
        tween?.Kill();
        tween = CreateTween();
        tween.TweenProperty(selector, "scale", targetScale, SELECTOR_TWEEN_DURATION);
    }

    // Expects -1 for left and 1 for right.
    private void Scroll(int direction)
    {
        if (_state == SetupState.Idle)
        {
            // Skip over disabled buttons. Stay put if there are no enabled ones that way.
            for (int index = (int)_selectedOption + direction; index >= 0 && index < _optionLabels.Length; index += direction)
            {
                if (IsOptionEnabled((SetupOption)index))
                {
                    HoverOption((SetupOption)index);
                    break;
                }
            }
        }
        else if (_state == SetupState.ChoosingPlayer)
        {
            int index = Mathf.Clamp(_players.IndexOf(_chosenPlayer) + direction, 0, _players.Count - 1);
            if (_players[index] != _chosenPlayer)
            {
                OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll);
            }
            ChoosePlayer(_players[index]);
        }
        // In the selectors, choosing the option on the right scrolls everything to the left, and vice versa.
        else if (_state == SetupState.SelectingSprite)
        {
            if (direction > 0)
            {
                _spriteSelector.ScrollLeft();
            }
            else
            {
                _spriteSelector.ScrollRight();
            }
        }
        else if (_state == SetupState.SelectingColor)
        {
            if (direction > 0)
            {
                _colorSelector.ScrollLeft();
            }
            else
            {
                _colorSelector.ScrollRight();
            }
        }
        // Yes is on the left, and no is on the right.
        else if (_state == SetupState.Confirming)
        {
            HoverConfirmChoice(direction < 0);
        }
    }

    private void Confirm()
    {
        switch (_state)
        {
            case SetupState.Idle:
                ConfirmOption();
                break;
            case SetupState.ChoosingPlayer:
                ConfirmPlayer();
                break;
            case SetupState.SelectingSprite:
                ConfirmSprite();
                break;
            case SetupState.SelectingColor:
                ConfirmColor();
                break;
            case SetupState.Confirming:
                ConfirmChoice();
                break;
        }
    }

    private void Back()
    {
        switch (_state)
        {
            case SetupState.ChoosingPlayer:
                ReturnToOptions();
                break;
            case SetupState.EnteringName:
                CancelName();
                break;
            case SetupState.SelectingSprite:
                CancelSprite();
                break;
            case SetupState.SelectingColor:
                CancelColor();
                break;
            case SetupState.Confirming:
                CancelConfirmation();
                break;
        }
    }

    public override void _Ready()
    {
        base._Ready();

        // The selectors are placed at full size in the scene, and stay hidden until needed.
        _selectorScale = _spriteSelector.Scale;
        _spriteSelector.Scale = HIDDEN_SCALE;
        _colorSelector.Scale = HIDDEN_SCALE;
        _confirmation.Scale = HIDDEN_SCALE;
        _nameEntry.Visible = false;
        _nameEdit.TextSubmitted += OnNameSubmitted;
        _nameEdit.TextChanged += OnNameTextChanged;

        for (int i = 0; i < _optionLabels.Length; i++)
        {
            SetupOption option = (SetupOption)i;
            MenuOptionLabel label = _optionLabels[i];
            label.MouseEntered += () => OnOptionMouseEntered(option);
            label.GuiInput += (InputEvent @event) => OnOptionGuiInput(label, option, @event);
        }
        HighlightOption(SetupOption.AddPlayer);
        UpdateOptionsEnabled();

        for (int i = 0; i < _confirmLabels.Length; i++)
        {
            bool yes = i == 0;
            MenuOptionLabel label = _confirmLabels[i];
            label.MouseEntered += () => OnConfirmMouseEntered(yes);
            label.GuiInput += (InputEvent @event) => OnConfirmGuiInput(label, yes, @event);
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

        // Get the action pressed. Any device can be used, since players join one at a time.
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

        // While typing a name, every other input belongs to the text box.
        if (_state == SetupState.EnteringName && action != Settings.InputAction.BACK)
        {
            return;
        }

        if (action == Settings.InputAction.MOVE_LEFT)
        {
            Scroll(-1);
        }
        else if (action == Settings.InputAction.MOVE_RIGHT)
        {
            Scroll(1);
        }
        else if (action == Settings.InputAction.JUMP || action == Settings.InputAction.CONFIRM)
        {
            // Eat the press so it isn't also typed into the name text box if this opens it.
            GetViewport().SetInputAsHandled();
            Confirm();
        }
        else if (action == Settings.InputAction.BACK)
        {
            // Eat the press so the name text box doesn't also react to it.
            GetViewport().SetInputAsHandled();
            Back();
        }
    }

    private void HandleMoveAxis(InputEventJoypadMotion motion)
    {
        int direction = _stickPresses.GetPress(motion);
        if (direction != 0)
        {
            Scroll(direction);
        }
    }

    private void OnOptionMouseEntered(SetupOption option)
    {
        if (_state == SetupState.Idle && IsOptionEnabled(option))
        {
            HoverOption(option);
        }
    }

    private void OnOptionGuiInput(MenuOptionLabel label, SetupOption option, InputEvent @event)
    {
        if (_state != SetupState.Idle || IsOptionEnabled(option) == false)
        {
            return;
        }

        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            label.AcceptEvent();
            HighlightOption(option);
            ConfirmOption();
        }
    }

    private void OnConfirmMouseEntered(bool yes)
    {
        if (_state == SetupState.Confirming)
        {
            HoverConfirmChoice(yes);
        }
    }

    private void OnConfirmGuiInput(MenuOptionLabel label, bool yes, InputEvent @event)
    {
        if (_state != SetupState.Confirming)
        {
            return;
        }

        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            label.AcceptEvent();
            HighlightConfirmChoice(yes);
            ConfirmChoice();
        }
    }
}
