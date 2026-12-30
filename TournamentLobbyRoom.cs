using Godot;
using System;
using System.Collections.Generic;

// One player's room in the tournament lobby, with a change station where they select which employee they are.
// The station works like the elevator in Lobby. Its doors are closed while selecting, so players are only seen as an employee.
public partial class TournamentLobbyRoom : Node2D
{
    private enum RoomState
    {
        // Nobody has joined yet.
        Empty,
        // Choosing an employee, behind the closed doors of the change station.
        Selecting,
        // Waiting for the doors to open.
        LeavingStation,
        Walking,
        // Waiting for the doors to close.
        EnteringStation,
    }

    private const float ENTER_STATION_DURATION = 0.25f;
    private const float LEAVE_STATION_DURATION = 0.25f;
    private const float SELECTOR_TWEEN_DURATION = 0.25f;
    private const float WINDOW_RESIZE_DURATION = 0.25f;
    // The animations are as slow as Lobby's elevator at normal speed.
    private const float DOORS_SPEED = 2.0f;
    // Nodes can't be scaled to exactly zero without breaking their transform.
    private static readonly Vector2 HIDDEN_SCALE = new Vector2(0.00001f, 0.00001f);
    private static readonly Vector4 NORMAL_MODULATION = new Vector4(1.0f, 1.0f, 1.0f, 1.0f);
    private static readonly Vector4 STATION_MODULATION = new Vector4(0.5f, 0.5f, 0.5f, 1.0f);

    // The inside of the change station. Walking into it starts a selection.
    [Export]
    private Sprite2D _stationInterior;
    // Where the player stands while in the change station.
    [Export]
    private Node2D _stationPosition;
    [Export]
    private AnimationPlayer _doorsAnimPlayer;
    // Holds the player, so they're drawn between the inside of the change station and its doors.
    [Export]
    private Node2D _playerParent;
    [Export]
    private EmployeeSelector _employeeSelector;
    // Holds the status and the selector. Resizes to fit them, and hides whatever doesn't fit yet while it does.
    [Export]
    private RetroWindow _window;
    [Export]
    private Label _statusLabel;
    // Kept between the status and each side of the window.
    [Export]
    private Vector2 _statusPadding = new Vector2(32.0f, 20.0f);
    // The least room there is inside the window while the selector is open, which also has the status above it.
    [Export]
    private Vector2 _selectingContentSize = new Vector2(430.0f, 354.0f);
    // The middle of the window until someone joins. Level with the middle of the change station.
    [Export]
    private float _emptyWindowCenterY = -128.0f;
    // The middle of the window once someone has joined. In the middle of the room.
    [Export]
    private float _joinedWindowCenterY = -238.0f;
    // Larger than names usually are, since there's more room here.
    [Export]
    private int _playerNameFontSize = 48;

    // Called when an employee is selected, or given up by going back into the change station.
    public event Action SelectionChanged;

    // Null until the player selects one.
    public EmployeeData SelectedEmployee { get; private set; } = null;
    // Only valid once someone has joined. -2 for AI.
    public int InputDevice { get; private set; } = -2;
    public bool IsJoined => _state != RoomState.Empty;

    private PackedScene _scientistScene = GD.Load<PackedScene>("res://entities/scientist/scientist.tscn");
    private RoomState _state = RoomState.Empty;
    private Scientist _player = null;
    // How the player currently looks. Kept apart from the employees in the match, so nothing here changes them.
    private EmployeeData _playerData = null;
    // Players are still in the station right after selecting, so they have to walk all the way out before they can use it again.
    private bool _hasLeftStation = true;
    private bool _locked = false;
    private Vector2 _selectorScale;
    // What the status says until someone joins, taken from the scene.
    private string _emptyStatusText;
    private float _windowCenterX;
    private Tween _windowTween = null;
    private Tween _selectorTween = null;

    // Opens the selector right away. The player isn't seen until they've selected an employee.
    public void Join(int inputDevice)
    {
        AddPlayer(inputDevice);
        StartSelecting();
    }

    // Empties the room, so anyone can join it again. Only works while selecting. Returns whether it did.
    public bool Leave()
    {
        if (_state != RoomState.Selecting)
        {
            return false;
        }

        OTMLogger.Instance.Info(this, $"Device {InputDevice} left.");
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        _state = RoomState.Empty;
        InputDevice = -2;

        // Out of the tree first, so nothing uses the data after it's freed.
        _playerParent.RemoveChild(_player);
        _player.QueueFree();
        _player = null;
        FreePlayerData();

        _employeeSelector.CancelQueuedScroll();
        TweenSelectorScale(HIDDEN_SCALE);
        _statusLabel.Text = _emptyStatusText;
        ResizeWindow(GetWindowRect(_emptyWindowCenterY, Vector2.Zero));
        return true;
    }

    // Takes the room for AI, which always plays as the given employee.
    public void JoinAI(EmployeeData employee)
    {
        AddPlayer(-2);
        // It only stands there, since AI doesn't know how to move outside of mini-games.
        _player.TryGetController()?.Free();
        SelectEmployee(employee);
        // There's nothing to wait for from AI.
        _window.Visible = false;
    }

    // Puts a new player behind the closed doors of the change station.
    private void AddPlayer(int inputDevice)
    {
        InputDevice = inputDevice;

        _playerData = new EmployeeData();
        _playerData.inputDevice = inputDevice;

        _player = _scientistScene.Instantiate<Scientist>();
        _player.InitializeScientist(_playerData, new Godot.Collections.Dictionary<MatchData.MatchModifier, int>());
        _playerParent.AddChild(_player);
        _player.SetNameFontSize(_playerNameFontSize);
        _player.GlobalPosition = _stationPosition.GlobalPosition;
        (_player.Sprite.Material as ShaderMaterial).SetShaderParameter("modulation", STATION_MODULATION);
        SetPlayerStopped(true);
    }

    // Changes who can be selected in this room.
    public void SetAvailableEmployees(List<EmployeeData> employees)
    {
        _employeeSelector.SetEmployees(employees);
    }

    // Keeps the player out of the change station once the match is starting.
    public void Lock()
    {
        _locked = true;
    }

    // Expects -1 for left and 1 for right.
    public void Scroll(int direction)
    {
        if (_state != RoomState.Selecting)
        {
            return;
        }

        // Choosing the employee on the right scrolls everyone to the left, and vice versa.
        if (direction > 0)
        {
            _employeeSelector.ScrollLeft();
        }
        else
        {
            _employeeSelector.ScrollRight();
        }
    }

    // Returns whether the input was used, in which case the player shouldn't also jump.
    public bool Confirm()
    {
        if (_state != RoomState.Selecting)
        {
            return false;
        }

        EmployeeData employee = _employeeSelector.GetSelectedEmployee();
        if (employee != null)
        {
            OTMLogger.Instance.Info(this, $"Device {InputDevice} selected {employee.DisplayName}.");
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
            SelectEmployee(employee);
        }
        return true;
    }

    private async void EnterStation()
    {
        _state = RoomState.EnteringStation;
        SetPlayerStopped(true);

        // Give their employee back, so anyone can select them.
        EmployeeData previousEmployee = SelectedEmployee;
        SelectedEmployee = null;
        SelectionChanged?.Invoke();
        _employeeSelector.SetEmployee(previousEmployee);

        Tween enterTween = CreateTween().SetParallel(true);
        enterTween.TweenProperty(_player, "global_position", _stationPosition.GlobalPosition, ENTER_STATION_DURATION)
            .SetEase(Tween.EaseType.Out)
            .SetTrans(Tween.TransitionType.Cubic);
        enterTween.TweenProperty(_player.Sprite.Material, "shader_parameter/modulation", STATION_MODULATION, ENTER_STATION_DURATION);
        await ToSignal(enterTween, Tween.SignalName.Finished);

        // Behind the doors.
        _player.ZIndex = 0;
        _doorsAnimPlayer.Play("close_doors", customSpeed: DOORS_SPEED);
        await ToSignal(_doorsAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);

        StartSelecting();
    }

    // Expects the player to be behind closed doors.
    private void StartSelecting()
    {
        _player.Visible = false;
        _statusLabel.Text = "Who are you?";
        ResizeWindow(GetWindowRect(_joinedWindowCenterY, _selectingContentSize));
        TweenSelectorScale(_selectorScale);
        _state = RoomState.Selecting;
    }

    private async void SelectEmployee(EmployeeData employee)
    {
        _state = RoomState.LeavingStation;
        _employeeSelector.CancelQueuedScroll();
        TweenSelectorScale(HIDDEN_SCALE);

        SelectedEmployee = employee;
        _player.UpdateSprite(employee.EmployeeTexture);
        _player.UpdateColor(employee.EmpColor);
        _player.UpdateName(employee.PlayerName);
        _player.Visible = true;
        _statusLabel.Text = "Ready!";
        ResizeWindow(GetWindowRect(_joinedWindowCenterY, Vector2.Zero));
        SelectionChanged?.Invoke();

        _doorsAnimPlayer.Play("open_doors", customSpeed: DOORS_SPEED);
        await ToSignal(_doorsAnimPlayer, AnimationPlayer.SignalName.AnimationFinished);

        // Let the player walk out, in front of the doors.
        _player.ZIndex = 1;
        CreateTween().TweenProperty(_player.Sprite.Material, "shader_parameter/modulation", NORMAL_MODULATION, LEAVE_STATION_DURATION);
        SetPlayerStopped(false);
        _hasLeftStation = false;
        _state = RoomState.Walking;
    }

    // Input is ignored rather than disabling the player, so their controller still notices keys being released.
    private void SetPlayerStopped(bool stopped)
    {
        _player.SetIgnoreInput(stopped);
        _player.SetMovementLocked(stopped);
    }

    private void TweenSelectorScale(Vector2 targetScale)
    {
        // A quick player can come back before the selector has finished closing.
        _selectorTween?.Kill();
        _selectorTween = CreateTween();
        _selectorTween.TweenProperty(_employeeSelector, "scale", targetScale, SELECTOR_TWEEN_DURATION);
    }

    // Where the window goes to fit the status it has now, at least as big inside as the given size.
    private Rect2 GetWindowRect(float centerY, Vector2 minContentSize)
    {
        Vector2 contentSize = (_statusLabel.GetMinimumSize() + _statusPadding * 2.0f).Max(minContentSize);
        Vector2 windowSize = _window.GetSizeForContent(contentSize);
        return new Rect2((new Vector2(_windowCenterX, centerY) - windowSize / 2.0f).Round(), windowSize);
    }

    private void ResizeWindow(Rect2 rect)
    {
        // A quick player can select before the window has finished resizing.
        _windowTween?.Kill();
        _windowTween = CreateTween().SetParallel(true).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        _windowTween.TweenProperty(_window, "position", rect.Position, WINDOW_RESIZE_DURATION);
        _windowTween.TweenProperty(_window, "size", rect.Size, WINDOW_RESIZE_DURATION);
    }

    private bool IsPlayerInStation()
    {
        // Any part of the player counts, right to the edges of the station. Height is ignored, so jumping in front of
        // the station doesn't count as leaving it.
        Rect2 station = _stationInterior.GlobalTransform * _stationInterior.GetRect();
        Vector2 playerSpan = _player.GetGlobalBodySpan();
        return playerSpan.Y > station.Position.X && playerSpan.X < station.End.X;
    }

    public override void _Ready()
    {
        base._Ready();

        // The selector is placed at full size in the scene, and stays hidden until needed.
        _selectorScale = _employeeSelector.Scale;
        _employeeSelector.Scale = HIDDEN_SCALE;

        // The window is placed for selecting in the scene, but nobody has joined yet.
        _emptyStatusText = _statusLabel.Text;
        _windowCenterX = _window.GetRect().GetCenter().X;
        Rect2 windowRect = GetWindowRect(_emptyWindowCenterY, Vector2.Zero);
        _window.Position = windowRect.Position;
        _window.Size = windowRect.Size;
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);

        if (_state != RoomState.Walking || _locked)
        {
            return;
        }

        if (IsPlayerInStation() == false)
        {
            _hasLeftStation = true;
        }
        else if (_hasLeftStation)
        {
            EnterStation();
        }
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        FreePlayerData();
    }

    // Employee data isn't in the tree, so it must be freed by hand.
    private void FreePlayerData()
    {
        _playerData?.Free();
        _playerData = null;
    }
}
