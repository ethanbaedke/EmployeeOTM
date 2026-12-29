using Godot;
using System;

public partial class SwagCannon : Node2D
{
    [Signal]
    public delegate void SwagBoxFiredEventHandler(SwagBox swagBox);

    [Export]
    private Node2D _firePosition;
    // Minimum time between shots, in seconds. Holding jump fires at this rate.
    [Export]
    private float _fireInterval = 0.25f;
    // Fastest the cannon can move sideways, in pixels per second.
    [Export]
    private float _maxSpeed = 1200.0f;

    private int _inputDevice = -2;
    private int _directionalInput = 0;
    private float _velocity = 0;
    private bool _fireHeld = false;
    // Set on press and cleared each physics frame, so a tap shorter than one frame still fires.
    private bool _firePressed = false;
    private float _fireCooldown = 0.0f;
    private PackedScene _swagBoxScene = GD.Load<PackedScene>("res://entities/swag_box.tscn");

    public void SetInputDevice(int device)
    {
        _inputDevice = device;
    }

    /// <summary>Steers the cannon from code (-1 left, 0 none, 1 right), such as for tutorial scenes.</summary>
    public void SetDirectionalInput(int direction)
    {
        _directionalInput = direction;
    }

    public void FireSwag()
    {
        SwagBox swagBox = _swagBoxScene.Instantiate<SwagBox>();
        this.GetParent().AddChild(swagBox);
        swagBox.GlobalPosition = _firePosition.GlobalPosition;
        EmitSignal("SwagBoxFired", swagBox);
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);

        _fireCooldown = Mathf.Max(_fireCooldown - (float)delta, 0.0f);
        if ((_fireHeld || _firePressed) && _fireCooldown <= 0.0f)
        {
            FireSwag();
            _fireCooldown = _fireInterval;
        }
        _firePressed = false;

        if (_directionalInput != 0)
        {
            _velocity += _directionalInput * 100.0f * (float)delta;
        }
        else
        {
            _velocity = Mathf.MoveToward(_velocity, 0.0f, 100.0f * (float)delta);
        }

        // _velocity is in pixels per physics frame, so convert the limit to match.
        float maxSpeedPerFrame = _maxSpeed * (float)delta;
        _velocity = Mathf.Clamp(_velocity, -maxSpeedPerFrame, maxSpeedPerFrame);

        float newX = this.Position.X + _velocity;
        if (newX < 100.0f)
        {
            newX = 100.0f;
            _velocity = -_velocity * 0.5f;
        }
        else if (newX > 1820.0f)
        {
            newX = 1820.0f;
            _velocity = -_velocity * 0.5f;
        }
        this.Position = new Vector2(newX, this.Position.Y);
    }

    private bool _leftKeyDown = false;
    private bool _rightKeyDown = false;
    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        if (@event.IsEcho()) return;

        int deviceInd = @event.Device;
        if (@event is InputEventKey)
        {
            deviceInd = -1;
        }
        if (deviceInd != _inputDevice) return;

        if (@event is InputEventKey keyEvent)
        {
            Settings.InputAction action = OTMSaveData.Instance.Settings.GetActionFromKey(keyEvent.Keycode);
            if (action == Settings.InputAction.MOVE_LEFT)
            {
                if (keyEvent.Pressed)
                {
                    _leftKeyDown = true;
                    _directionalInput -= 1;
                }
                else if (_leftKeyDown)
                {
                    _leftKeyDown = false;
                    _directionalInput += 1;
                }
            }
            else if (action == Settings.InputAction.MOVE_RIGHT)
            {
                if (keyEvent.Pressed)
                {
                    _rightKeyDown = true;
                    _directionalInput += 1;
                }
                else if (_rightKeyDown)
                {
                    _rightKeyDown = false;
                    _directionalInput -= 1;
                }
            }
            else if (action == Settings.InputAction.JUMP)
            {
                _fireHeld = keyEvent.Pressed;
                _firePressed |= keyEvent.Pressed;
            }
        }
        else if (@event is InputEventJoypadMotion motionEvent)
        {
            Settings.InputAction action = OTMSaveData.Instance.Settings.GetActionFromAxis(motionEvent.Axis);

            if (action == Settings.InputAction.MOVE_AXIS)
            {
                if (motionEvent.AxisValue >= 0.8f)
                {
                    _directionalInput = 1;
                }
                else if (motionEvent.AxisValue <= -0.8f)
                {
                    _directionalInput = -1;
                }
                else
                {
                    _directionalInput = 0;
                }
            }
        }
        else if (@event is InputEventJoypadButton buttonEvent)
        {
            Settings.InputAction action = OTMSaveData.Instance.Settings.GetActionFromButton(buttonEvent.ButtonIndex);

            if (action == Settings.InputAction.JUMP)
            {
                _fireHeld = buttonEvent.Pressed;
                _firePressed |= buttonEvent.Pressed;
            }
        }
    }
}
