using Godot;
using System;
using System.Threading.Tasks;

// The first menu of a tournament. Players choose to set up a new tournament or continue a saved one.
// Shown by Attract, in the same window as the main menu.
public partial class TournamentEntryPoint : MarginContainer
{
    public enum EntryOption
    {
        NewTournament,
        LoadTournament,
        // The back button, also chosen by pressing back.
        Exit,
    }

    private static readonly Color DISABLED_MODULATE = new Color(1.0f, 1.0f, 1.0f, 0.35f);

    [Signal]
    private delegate void EntryFinishedEventHandler(int option);

    // Ordered to match EntryOption.
    [Export]
    private MenuOptionLabel[] _optionLabels = new MenuOptionLabel[3];

    private EntryOption _selectedOption = EntryOption.NewTournament;
    private bool _hasSaves = false;
    private bool _inputEnabled = false;
    private StickPressTracker _stickPresses = new StickPressTracker();

    // Waits for the players to choose an option. No input is accepted until this is called.
    public async Task<EntryOption> GetSelection()
    {
        _inputEnabled = true;
        Variant[] returnValues = await ToSignal(this, SignalName.EntryFinished);
        return (EntryOption)returnValues[0].AsInt32();
    }

    // Loading needs something to load.
    private bool IsOptionEnabled(EntryOption option)
    {
        return option != EntryOption.LoadTournament || _hasSaves;
    }

    private void HighlightOption(EntryOption option)
    {
        _selectedOption = option;
        for (int i = 0; i < _optionLabels.Length; i++)
        {
            _optionLabels[i].SetHighlighted(i == (int)option);
        }
    }

    // Highlights an option the player moved to, with a sound if it's a different one.
    private void HoverOption(EntryOption option)
    {
        if (option != _selectedOption)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll, ignoreMute: true);
        }
        HighlightOption(option);
    }

    // Skips over disabled options. Stays put if there are no enabled ones that way.
    private void MoveSelection(int direction)
    {
        for (int index = (int)_selectedOption + direction; index >= 0 && index < _optionLabels.Length; index += direction)
        {
            if (IsOptionEnabled((EntryOption)index))
            {
                HoverOption((EntryOption)index);
                break;
            }
        }
    }

    private void Finish(EntryOption option)
    {
        if (_inputEnabled == false || IsOptionEnabled(option) == false)
        {
            return;
        }

        OTMLogger.Instance.Info(this, $"Tournament entry option {option} chosen.");
        _inputEnabled = false;
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect, ignoreMute: true);
        EmitSignal(SignalName.EntryFinished, (int)option);
    }

    public override void _Ready()
    {
        base._Ready();

        _hasSaves = OTMSaveData.Instance.HasTournamentSaves();

        for (int i = 0; i < _optionLabels.Length; i++)
        {
            EntryOption option = (EntryOption)i;
            MenuOptionLabel label = _optionLabels[i];
            label.Modulate = IsOptionEnabled(option) ? Colors.White : DISABLED_MODULATE;
            label.MouseEntered += () => OnOptionMouseEntered(option);
            label.GuiInput += (InputEvent @event) => OnOptionGuiInput(label, option, @event);
        }
        HighlightOption(EntryOption.NewTournament);
    }

    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        // Mouse input is handled by each button.
        if (_inputEnabled == false || @event is InputEventMouse)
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

        // The options are stacked, but left and right work too, like the other menus.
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
            Finish(_selectedOption);
        }
        else if (action == Settings.InputAction.BACK)
        {
            GetViewport().SetInputAsHandled();
            Finish(EntryOption.Exit);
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

    private void OnOptionMouseEntered(EntryOption option)
    {
        if (_inputEnabled && IsOptionEnabled(option))
        {
            HoverOption(option);
        }
    }

    private void OnOptionGuiInput(MenuOptionLabel label, EntryOption option, InputEvent @event)
    {
        if (_inputEnabled == false || IsOptionEnabled(option) == false)
        {
            return;
        }

        if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
        {
            label.AcceptEvent();
            HighlightOption(option);
            Finish(option);
        }
    }
}
