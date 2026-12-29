using Godot;
using System;
using System.Collections.Generic;

// Works like ColorSelector and SpriteSelector, but for choosing between employees.
// The employees to choose from can change while it's open.
public partial class EmployeeSelector : Node2D
{
    [Export]
    private AnimationPlayer _animPlayer;
    [Export]
    private Sprite2D _backLeft;
    [Export]
    private Sprite2D _left;
    [Export]
    private Sprite2D _backRight;
    [Export]
    private Sprite2D _right;
    // Each has a child NameLabel above it, which names whoever it's showing.
    [Export]
    private Sprite2D _center;

    private List<EmployeeData> _employees = new List<EmployeeData>();
    private int _employeeIndex = 0;
    private bool _isShifting = false;
    private int _queuedScrollDir = 0;
    // True if the selected employee was taken away mid-scroll, so the one scrolling into view isn't the one selected.
    private bool _selectionLostWhileShifting = false;

    // Returns null if there's nobody to select, or if the selected employee isn't being shown yet.
    public EmployeeData GetSelectedEmployee()
    {
        if (_employees.Count == 0 || _selectionLostWhileShifting)
        {
            return null;
        }
        return _employees[_employeeIndex];
    }

    // Changes who can be selected. Stays on the same employee if they're still there, and otherwise moves to the next one.
    public void SetEmployees(List<EmployeeData> employees)
    {
        EmployeeData selected = _employees.Count > 0 ? _employees[_employeeIndex] : null;
        _employees = new List<EmployeeData>(employees);

        int newIndex = _employees.IndexOf(selected);
        bool selectionLost = newIndex == -1;
        if (selectionLost)
        {
            // Whoever came after them is now in their spot.
            newIndex = _employeeIndex < _employees.Count ? _employeeIndex : 0;
        }
        _employeeIndex = newIndex;

        // Changing the sprites mid-scroll would restart the animation. They're updated when it finishes instead.
        if (_isShifting)
        {
            _selectionLostWhileShifting |= selectionLost;
        }
        else
        {
            UpdateEmployees();
        }
    }

    public void SetEmployee(EmployeeData employee)
    {
        int index = _employees.IndexOf(employee);
        if (index == -1)
        {
            OTMLogger.Instance.Error(this, "Attempting to set employee but input employee not found in list.");
            return;
        }

        _employeeIndex = index;
        if (_isShifting == false)
        {
            UpdateEmployees();
        }
    }

    // Drops a scroll that's waiting for the current one to finish, so the selection can't change after it's confirmed.
    public void CancelQueuedScroll()
    {
        _queuedScrollDir = 0;
    }

    public void ScrollLeft()
    {
        Scroll(-1);
    }

    public void ScrollRight()
    {
        Scroll(1);
    }

    // Expects -1 to move everyone to the left, which selects the employee on the right, and 1 for the opposite.
    private async void Scroll(int direction)
    {
        if (_isShifting)
        {
            _queuedScrollDir = direction;
            return;
        }

        _queuedScrollDir = 0;
        // With one employee left, scrolling still plays, and lands back on them.
        if (_employees.Count == 0)
        {
            return;
        }

        _isShifting = true;
        _employeeIndex = Mathf.PosMod(_employeeIndex - direction, _employees.Count);

        _animPlayer.Play(direction < 0 ? "scroll_left" : "scroll_right");
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll);
        await ToSignal(_animPlayer, AnimationPlayer.SignalName.AnimationFinished);

        _isShifting = false;
        _selectionLostWhileShifting = false;
        UpdateEmployees();
    }

    private void UpdateEmployees()
    {
        _animPlayer.Seek(0, true);

        UpdateEmployee(_backLeft, -2);
        UpdateEmployee(_left, -1);
        UpdateEmployee(_center, 0);
        UpdateEmployee(_right, 1);
        UpdateEmployee(_backRight, 2);
    }

    private void UpdateEmployee(Sprite2D sprite, int indexOffset)
    {
        // Like the other selectors, the choices wrap around, so the last employee left is shown beside themselves.
        sprite.Visible = _employees.Count > 0;
        if (sprite.Visible == false)
        {
            return;
        }

        EmployeeData employee = _employees[Mathf.PosMod(_employeeIndex + indexOffset, _employees.Count)];
        sprite.Texture = employee.EmployeeTexture;
        Label nameLabel = sprite.GetNode<Label>("NameLabel");
        nameLabel.Text = employee.DisplayName;
        employee.EmpColor.StyleName(nameLabel);
        ShaderMaterial mat = sprite.Material as ShaderMaterial;
        mat.SetShaderParameter("primary", employee.EmpColor.PrimaryColor);
        mat.SetShaderParameter("secondary", employee.EmpColor.SecondaryColor);
        mat.SetShaderParameter("tertiary", employee.EmpColor.TertiaryColor);
    }

    public override void _Ready()
    {
        base._Ready();

        UpdateEmployees();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (_isShifting == false && _queuedScrollDir != 0)
        {
            Scroll(_queuedScrollDir);
        }
    }
}
