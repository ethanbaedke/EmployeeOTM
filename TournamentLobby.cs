using Godot;
using System;
using System.Collections.Generic;
using System.Linq;
using FMOD.Studio;

// Shown before a tournament match, so each player can select which employee in the match they are.
// AI takes a room for each employee without a name, so only the named ones are left to select.
public partial class TournamentLobby : Node2D
{
    // Matches the thresholds used in Lobby.
    private const float AXIS_PRESS_THRESHOLD = 0.8f;
    private const float AXIS_RELEASE_THRESHOLD = 0.7f;

    // Everyone's input device is set by the time this is emitted.
    [Signal]
    public delegate void PlayersReadyEventHandler();

    // Filled in order as players join.
    [Export]
    private TournamentLobbyRoom[] _rooms = new TournamentLobbyRoom[4];

    private EmployeeData[] _employees = new EmployeeData[0];
    private bool _playersReady = false;
    // Set once the match is starting, so no more input is accepted.
    private bool _finished = false;
    private Dictionary<int, bool> _deviceJoypadAxisActive = new Dictionary<int, bool>();

    // Must be called after this is added to the tree.
    public void InitializeLobby(EmployeeData[] employees)
    {
        _employees = employees;

        // AI goes in the last rooms, since players fill them from the first.
        EmployeeData[] aiEmployees = employees.Where(employee => employee.PlayerName.Length == 0).ToArray();
        for (int i = 0; i < aiEmployees.Length; i++)
        {
            _rooms[_rooms.Length - aiEmployees.Length + i].JoinAI(aiEmployees[i]);
        }
        UpdateAvailableEmployees();
    }

    // Employees that have been selected are taken out of every room's selector.
    private void UpdateAvailableEmployees()
    {
        List<EmployeeData> available = _employees.Where(employee => _rooms.Any(room => room.SelectedEmployee == employee) == false).ToList();
        foreach (TournamentLobbyRoom room in _rooms)
        {
            room.SetAvailableEmployees(available);
        }
    }

    private void OnSelectionChanged()
    {
        UpdateAvailableEmployees();
        UpdatePlayersReady();
    }

    private void UpdatePlayersReady()
    {
        // There's a room for every employee in the match, so this also waits for every player to join.
        bool ready = _rooms.All(room => room.SelectedEmployee != null);
        if (ready == _playersReady)
        {
            return;
        }
        _playersReady = ready;

        // Like in Lobby, the music moves on once everyone is ready, and the match starts when it reaches the buildup.
        if (ready)
        {
            OTMLogger.Instance.Info(this, "All players ready. Waiting for music.");
            OtmAudioManager.Instance.LeaveLobbyMusic();
        }
        else
        {
            OtmAudioManager.Instance.StayInLobbyMusic();
        }
    }

    private void FinishLobby()
    {
        OTMLogger.Instance.Info(this, "Starting match.");
        _finished = true;

        foreach (TournamentLobbyRoom room in _rooms)
        {
            room.Lock();
            room.SelectedEmployee.inputDevice = room.InputDevice;
        }
        EmitSignal(SignalName.PlayersReady);
    }

    private void JoinPlayer(int device)
    {
        TournamentLobbyRoom emptyRoom = _rooms.FirstOrDefault(room => room.IsJoined == false);
        if (emptyRoom == null)
        {
            return;
        }

        OTMLogger.Instance.Info(this, $"Device {device} joined.");
        emptyRoom.Join(device);
    }

    private void OnGameMusicCallback(OtmAudioManager.MusicCallbackData data)
    {
        // This repeats for as long as the music is in the buildup, so it's fine if players aren't ready the first time.
        if (data.Type == EVENT_CALLBACK_TYPE.TIMELINE_MARKER && data.MarkerName == "Buildup0" && _playersReady && _finished == false)
        {
            FinishLobby();
        }
    }

    public override void _Ready()
    {
        base._Ready();

        // Let dust particles land on the ground.
        GroundOccluders.AddToScene(this, this);

        foreach (TournamentLobbyRoom room in _rooms)
        {
            room.SelectionChanged += OnSelectionChanged;
        }
        OtmAudioManager.Instance.GameMusicCallback += OnGameMusicCallback;
        OtmPauseMenu.Instance.AllowPause(this);
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        OtmAudioManager.Instance.GameMusicCallback -= OnGameMusicCallback;
        OtmPauseMenu.Instance.DisallowPause(this);
    }

    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        if (_finished || @event is InputEventMouse)
        {
            return;
        }

        // Get the device and the action pressed.
        int device = @event.Device;
        Settings.InputAction action = Settings.InputAction.NONE;
        if (@event is InputEventKey keyEvent)
        {
            device = -1;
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
        TournamentLobbyRoom playerRoom = _rooms.FirstOrDefault(room => room.IsJoined && room.InputDevice == device);

        // Axis motion is handled before the press check, so releasing the stick resets it.
        if (action == Settings.InputAction.MOVE_AXIS)
        {
            HandleMoveAxis(playerRoom, device, (@event as InputEventJoypadMotion).AxisValue);
            return;
        }

        // Only accept initial presses (no releases or holds).
        if (@event.IsPressed() == false || @event.IsEcho())
        {
            return;
        }

        if (action == Settings.InputAction.JUMP)
        {
            if (playerRoom == null)
            {
                // Eat the press so the new player doesn't also jump.
                GetViewport().SetInputAsHandled();
                JoinPlayer(device);
            }
            else if (playerRoom.Confirm())
            {
                // Eat the press so the player doesn't also jump out of the change station.
                GetViewport().SetInputAsHandled();
            }
        }
        else if (action == Settings.InputAction.MOVE_LEFT)
        {
            playerRoom?.Scroll(-1);
        }
        else if (action == Settings.InputAction.MOVE_RIGHT)
        {
            playerRoom?.Scroll(1);
        }
    }

    private void HandleMoveAxis(TournamentLobbyRoom room, int device, float axisValue)
    {
        // Tracked even while walking, so holding the stick on the way into the change station doesn't also scroll.
        _deviceJoypadAxisActive.TryGetValue(device, out bool axisActive);
        if (axisActive == false && Mathf.Abs(axisValue) >= AXIS_PRESS_THRESHOLD)
        {
            room?.Scroll(Mathf.Sign(axisValue));
            _deviceJoypadAxisActive[device] = true;
        }
        else if (Mathf.Abs(axisValue) <= AXIS_RELEASE_THRESHOLD)
        {
            _deviceJoypadAxisActive[device] = false;
        }
    }
}
