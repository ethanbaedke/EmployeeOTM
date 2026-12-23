using Godot;
using System;
using System.Collections.Generic;

// The first screen of a tournament. Players choose to set up a new tournament or continue a saved one.
public partial class TournamentEntryPoint : Node2D
{
    public enum EntryOption
    {
        NewTournament,
        LoadTournament,
        // The back button, also chosen by pressing back.
        Exit,
    }

    // Matches the thresholds used in Lobby.
    private const float AXIS_PRESS_THRESHOLD = 0.8f;
    private const float AXIS_RELEASE_THRESHOLD = 0.7f;
    private static readonly Color DISABLED_MODULATE = new Color(1.0f, 1.0f, 1.0f, 0.35f);

    [Signal]
    public delegate void EntryFinishedEventHandler(int option);

    // Ordered to match EntryOption.
    [Export]
    private MenuOptionLabel[] _optionLabels = new MenuOptionLabel[3];

    private EntryOption _selectedOption = EntryOption.NewTournament;
    private bool _hasSaves = false;
    // Set once an option is chosen, so no more input is accepted.
    private bool _finished = false;
    private Dictionary<int, bool> _deviceJoypadAxisActive = new Dictionary<int, bool>();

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

    // Skips over disabled options. Stays put if there are no enabled ones that way.
    private void MoveSelection(int direction)
    {
        for (int index = (int)_selectedOption + direction; index >= 0 && index < _optionLabels.Length; index += direction)
        {
            if (IsOptionEnabled((EntryOption)index))
            {
                HighlightOption((EntryOption)index);
                break;
            }
        }
    }

    private void Finish(EntryOption option)
    {
        if (_finished || IsOptionEnabled(option) == false)
        {
            return;
        }

        OTMLogger.Instance.Info(this, $"Tournament entry option {option} chosen.");
        _finished = true;
        if (option != EntryOption.Exit)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        }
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
        if (_finished || @event is InputEventMouse)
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
            HandleMoveAxis(@event.Device, (@event as InputEventJoypadMotion).AxisValue);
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

    private void HandleMoveAxis(int device, float axisValue)
    {
        _deviceJoypadAxisActive.TryGetValue(device, out bool axisActive);
        if (axisActive == false && Mathf.Abs(axisValue) >= AXIS_PRESS_THRESHOLD)
        {
            MoveSelection((int)Mathf.Sign(axisValue));
            _deviceJoypadAxisActive[device] = true;
        }
        else if (Mathf.Abs(axisValue) <= AXIS_RELEASE_THRESHOLD)
        {
            _deviceJoypadAxisActive[device] = false;
        }
    }

    private void OnOptionMouseEntered(EntryOption option)
    {
        if (_finished == false && IsOptionEnabled(option))
        {
            HighlightOption(option);
        }
    }

    private void OnOptionGuiInput(MenuOptionLabel label, EntryOption option, InputEvent @event)
    {
        if (_finished || IsOptionEnabled(option) == false)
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
