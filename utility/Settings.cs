using Godot;
using System;
using System.Collections.Generic;

public partial class Settings : GodotObject
{
    public enum InputAction
    {
        NONE,
        MOVE_AXIS,
        MOVE_LEFT,
        MOVE_RIGHT,
        JUMP,
        UP_INPUT,
        DOWN_INPUT,
        VERTICAL_AXIS,
        BACK,
        // Selects menu options. Menus accept this as well as JUMP, but it does nothing during gameplay.
        CONFIRM,
        // Opens and closes the pause menu. Keyboards use BACK (Escape) for this instead, since they have no start button.
        PAUSE,
    }

    private Dictionary<Key, InputAction> keyMappings = null;
    public InputAction GetActionFromKey(Key key)
    {
        if (keyMappings.ContainsKey(key))
        {
            return keyMappings[key];
        }
        else
        {
            return InputAction.NONE;
        }
    }
    public void ResetKeyMappingsToDefault()
    {
        keyMappings = new Dictionary<Key, InputAction>
        {
            { Key.A, InputAction.MOVE_LEFT },
            { Key.Left, InputAction.MOVE_LEFT },
            { Key.D, InputAction.MOVE_RIGHT },
            { Key.Right, InputAction.MOVE_RIGHT },
            { Key.Space, InputAction.JUMP },
            { Key.W, InputAction.UP_INPUT },
            { Key.Up, InputAction.UP_INPUT },
            { Key.S, InputAction.DOWN_INPUT },
            { Key.Down, InputAction.DOWN_INPUT },
            { Key.Escape, InputAction.BACK },
            { Key.Enter, InputAction.CONFIRM },
            { Key.KpEnter, InputAction.CONFIRM },
        };
    }

    private Dictionary<JoyButton, InputAction> buttonMappings = null;
    public InputAction GetActionFromButton(JoyButton button)
    {
        if (buttonMappings.ContainsKey(button))
        {
            return buttonMappings[button];
        }
        else
        {
            return InputAction.NONE;
        }
    }
    public void ResetButtonMappingsToDefault()
    {
        buttonMappings = new Dictionary<JoyButton, InputAction>
        {
            { JoyButton.A, InputAction.JUMP },
            { JoyButton.B, InputAction.BACK },
            { JoyButton.Start, InputAction.PAUSE },
            { JoyButton.DpadUp, InputAction.UP_INPUT },
            { JoyButton.DpadDown, InputAction.DOWN_INPUT },
            { JoyButton.DpadLeft, InputAction.MOVE_LEFT },
            { JoyButton.DpadRight, InputAction.MOVE_RIGHT },
        };
    }

    private Dictionary<JoyAxis, InputAction> axisMappings = null;
    public InputAction GetActionFromAxis(JoyAxis axis)
    {
        if (axisMappings.ContainsKey(axis))
        {
            return axisMappings[axis];
        }
        else
        {
            return InputAction.NONE;
        }
    }
    public void ResetAxisMappingsToDefault()
    {
        axisMappings = new Dictionary<JoyAxis, InputAction>
        {
            { JoyAxis.LeftX, InputAction.MOVE_AXIS },
            { JoyAxis.LeftY, InputAction.VERTICAL_AXIS }
        };
    }

    public Settings()
    {
        ResetKeyMappingsToDefault();
        ResetButtonMappingsToDefault();
        ResetAxisMappingsToDefault();
    }
}
