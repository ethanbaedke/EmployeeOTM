using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Turns stick movement into single presses, like a d-pad, so menus move one option at a time.
// A push past the press threshold counts once, then the stick must come back near the center before it counts again.
// The whole stick is tracked rather than each axis, so a diagonal push, or a wobble on the other axis while one
// is held, can't count as another press.
public class StickPressTracker
{
    public const float PRESS_THRESHOLD = 0.8f;
    public const float RELEASE_THRESHOLD = 0.7f;

    // The last value given for each axis of each device.
    private readonly Dictionary<(int device, JoyAxis axis), float> _axisValues = new Dictionary<(int device, JoyAxis axis), float>();
    // Devices whose stick has pressed, and hasn't been released since.
    private readonly HashSet<int> _pressedDevices = new HashSet<int>();

    // Should be given every motion event for the axes a menu uses, including small ones, so releases are noticed.
    // Returns -1 or 1 if the motion is a new press in that direction along its axis, otherwise 0.
    public int GetPress(InputEventJoypadMotion motion)
    {
        int device = motion.Device;
        _axisValues[(device, motion.Axis)] = motion.AxisValue;

        if (_pressedDevices.Contains(device))
        {
            bool released = _axisValues.Where(pair => pair.Key.device == device).All(pair => Mathf.Abs(pair.Value) <= RELEASE_THRESHOLD);
            if (released)
            {
                _pressedDevices.Remove(device);
            }
            return 0;
        }

        if (Mathf.Abs(motion.AxisValue) >= PRESS_THRESHOLD)
        {
            _pressedDevices.Add(device);
            return Math.Sign(motion.AxisValue);
        }
        return 0;
    }
}
