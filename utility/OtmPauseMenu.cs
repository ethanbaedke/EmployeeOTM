using Godot;
using System.Collections.Generic;
using System.Threading.Tasks;

// Pauses the game behind a blurred screen, with options to resume or leave for the main menu.
// Only opens while a scene that allows it is running (the lobbies and mini-games), which add themselves with AllowPause.
// Runs while the game is paused, and ignores the time scale so a slow-motion zoom doesn't slow the menu down.
// The camera's zoom and time scale are driven by its own processing and tweens, which freeze with the pause,
// so the slow motion simply holds until the game resumes.
public partial class OtmPauseMenu : CanvasLayer
{
    public static OtmPauseMenu Instance { get; private set; } = null;

    // Ordered to match _optionLabels.
    private enum PauseOption
    {
        Resume,
        // Not implemented yet, so it can't be selected.
        Settings,
        MainMenu,
    }

    private enum PauseState
    {
        Closed,
        Open,
        // Fading in or out, or leaving for the main menu. No input is accepted.
        Transitioning,
    }

    private static readonly Color DISABLED_MODULATE = new Color(1.0f, 1.0f, 1.0f, 0.35f);

    // Blurs the game behind the menu.
    [Export]
    private ColorRect _blurRect;
    // The dimming and the window with the buttons, faded in and out together.
    [Export]
    private Control _content;
    [Export]
    private MenuOptionLabel[] _optionLabels = new MenuOptionLabel[3];
    // Covers everything while leaving for the main menu.
    [Export]
    private ColorRect _fadeRect;
    // The blur shader's blur_amount while the menu is open. The shader goes up to 2.
    [Export]
    private float _blurStrength = 1.0f;
    // Real seconds to fade the menu in or out.
    [Export]
    private float _fadeDuration = 0.2f;
    // Real seconds for each half of the fade through black when leaving for the main menu.
    [Export]
    private float _mainMenuFadeDuration = 0.4f;

    // Scenes that are running and allow pausing. The menu can open while there's at least one.
    private HashSet<Node> _pausableScenes = new HashSet<Node>();
    private PauseState _state = PauseState.Closed;
    private PauseOption _selectedOption = PauseOption.Resume;
    private ShaderMaterial _blurMaterial;
    // Real time spent paused, so clocks that use real time can leave it out.
    private ulong _pausedMsec = 0;
    private ulong _pauseStartMsec = 0;
    private StickPressTracker _stickPresses = new StickPressTracker();

    public bool IsPaused => _state != PauseState.Closed;

    // Real milliseconds since the game started, not counting time spent paused.
    // Use in place of Time.GetTicksMsec for anything timed in real time during gameplay.
    public static ulong UnpausedTicksMsec
    {
        get
        {
            ulong now = Time.GetTicksMsec();
            if (Instance == null)
            {
                return now;
            }

            ulong paused = Instance._pausedMsec;
            if (Instance.IsInsideTree() && Instance.GetTree().Paused)
            {
                paused += now - Instance._pauseStartMsec;
            }
            return now - paused;
        }
    }

    // Lets the menu open while the given scene is running. Call DisallowPause when it's done or leaving the tree.
    public void AllowPause(Node scene)
    {
        _pausableScenes.Add(scene);
    }

    public void DisallowPause(Node scene)
    {
        _pausableScenes.Remove(scene);
    }

    // Called when escape is about to pause the game. Return true to use the press for something else instead.
    // Doesn't affect any other way of pausing. Set back to null when the scene that set it is done.
    public System.Func<bool> EscapeOverride { get; set; } = null;

    private bool CanOpen()
    {
        // Scenes freed without saying so don't count.
        _pausableScenes.RemoveWhere(scene => IsInstanceValid(scene) == false || scene.IsInsideTree() == false);
        return _state == PauseState.Closed && _pausableScenes.Count > 0;
    }

    private bool IsOptionEnabled(PauseOption option)
    {
        return option != PauseOption.Settings;
    }

    private void HighlightOption(PauseOption option)
    {
        _selectedOption = option;
        for (int i = 0; i < _optionLabels.Length; i++)
        {
            _optionLabels[i].SetHighlighted(i == (int)option);
        }
    }

    // Highlights an option the player moved to, with a sound if it's a different one.
    private void HoverOption(PauseOption option)
    {
        if (option != _selectedOption)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll);
        }
        HighlightOption(option);
    }

    // Skips over disabled options. Stays put if there are no enabled ones that way.
    private void MoveSelection(int direction)
    {
        for (int index = (int)_selectedOption + direction; index >= 0 && index < _optionLabels.Length; index += direction)
        {
            if (IsOptionEnabled((PauseOption)index))
            {
                HoverOption((PauseOption)index);
                break;
            }
        }
    }

    private void SetBlur(float amount)
    {
        _blurMaterial.SetShaderParameter("blur_amount", amount);
    }

    private async void Open()
    {
        OTMLogger.Instance.Info(this, "Pausing game.");
        _state = PauseState.Transitioning;
        _pauseStartMsec = Time.GetTicksMsec();
        GetTree().Paused = true;
        OtmAudioManager.Instance.GameMusicInstance.setPaused(true);
        // FMOD only applies the pause on its next update, at the end of the frame. Update now so it stops straight away.
        FmodGodot.FmodAudioServer.Studio.update();

        HighlightOption(PauseOption.Resume);
        Visible = true;
        await FadeMenu(0.0f, 1.0f);
        _state = PauseState.Open;
    }

    private async void Resume()
    {
        OTMLogger.Instance.Info(this, "Resuming game.");
        _state = PauseState.Transitioning;
        // The game stays frozen until the menu is gone.
        await FadeMenu(1.0f, 0.0f);
        Visible = false;

        Unpause();
        _state = PauseState.Closed;
    }

    // Fades through black to the attract screen, reloading the game behind it.
    // Anything in progress is dropped. A tournament keeps its last save, from before the current match unless its winners were already decided.
    private async void ReturnToMainMenu()
    {
        OTMLogger.Instance.Info(this, "Returning to the main menu.");
        _state = PauseState.Transitioning;
        await FadeBlack(1.0f);

        // Hide the menu behind the black, so only the black is left to fade out.
        _content.Modulate = Colors.Transparent;
        SetBlur(0.0f);
        _blurRect.Visible = false;

        _pausableScenes.Clear();
        // A mini-game can be left in the middle of a slow-motion zoom.
        Engine.TimeScale = 1.0;
        OtmScreenEffects.Instance.RgbSplitBoost = 0.0f;
        OtmScreenEffects.Instance.MiniGameProgress = 0.0f;
        OtmAudioManager.Instance.ResetMusicToLobby();

        // The new game starts paused, so nothing in it moves until the old one is gone.
        if (OtmDesktop.Instance != null)
        {
            await OtmDesktop.Instance.ReloadGame();
        }
        else
        {
            // A scene is being run on its own.
            GetTree().ReloadCurrentScene();
        }
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Unpause();

        await FadeBlack(0.0f);
        Visible = false;
        _blurRect.Visible = true;
        _state = PauseState.Closed;
    }

    private void Unpause()
    {
        _pausedMsec += Time.GetTicksMsec() - _pauseStartMsec;
        GetTree().Paused = false;
        OtmAudioManager.Instance.GameMusicInstance.setPaused(false);
    }

    private async Task FadeMenu(float from, float to)
    {
        Tween tween = CreateTween().SetIgnoreTimeScale(true).SetParallel(true);
        tween.TweenProperty(_content, "modulate:a", to, _fadeDuration).From(from);
        tween.TweenMethod(Callable.From<float>(SetBlur), from * _blurStrength, to * _blurStrength, _fadeDuration);
        await ToSignal(tween, Tween.SignalName.Finished);
    }

    private async Task FadeBlack(float to)
    {
        Tween tween = CreateTween().SetIgnoreTimeScale(true);
        tween.TweenProperty(_fadeRect, "modulate:a", to, _mainMenuFadeDuration);
        await ToSignal(tween, Tween.SignalName.Finished);
    }

    private void ConfirmOption()
    {
        if (_state != PauseState.Open || IsOptionEnabled(_selectedOption) == false)
        {
            return;
        }

        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
        if (_selectedOption == PauseOption.Resume)
        {
            Resume();
        }
        else if (_selectedOption == PauseOption.MainMenu)
        {
            ReturnToMainMenu();
        }
    }

    public override void _Ready()
    {
        base._Ready();
        Instance = this;

        // Keeps running while everything else is paused.
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;
        _blurMaterial = (ShaderMaterial)_blurRect.Material;
        SetBlur(0.0f);
        _content.Modulate = Colors.Transparent;
        _fadeRect.Modulate = Colors.Transparent;

        for (int i = 0; i < _optionLabels.Length; i++)
        {
            PauseOption option = (PauseOption)i;
            MenuOptionLabel label = _optionLabels[i];
            label.Modulate = IsOptionEnabled(option) ? Colors.White : DISABLED_MODULATE;
            label.MouseEntered += () => OnOptionMouseEntered(option);
            label.GuiInput += (InputEvent @event) => OnOptionGuiInput(label, option, @event);
        }
    }

    // Not in _Ready, since this is moved into the game's viewport after it's ready.
    public override void _EnterTree()
    {
        base._EnterTree();

        Input.JoyConnectionChanged += OnJoyConnectionChanged;
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        Input.JoyConnectionChanged -= OnJoyConnectionChanged;
    }

    // A player whose controller drops out can't play, so stop the game until it's back.
    private void OnJoyConnectionChanged(long device, bool connected)
    {
        if (connected == false && CanOpen())
        {
            OTMLogger.Instance.Info(this, $"Device {device} disconnected.");
            Open();
        }
    }

    public override void _Notification(int what)
    {
        base._Notification(what);

        // Leaving the window freezes the game but not the music, which then runs ahead of it.
        // Pausing stops the music too, and the players come back to the menu.
        if (what == NotificationApplicationFocusOut && CanOpen())
        {
            Open();
        }
    }

    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        // Mouse input is handled by each button.
        if (_state == PauseState.Transitioning || @event is InputEventMouse)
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
        // Keyboards have no start button, so escape (back) pauses instead.
        bool pausePressed = action == Settings.InputAction.PAUSE || (@event is InputEventKey && action == Settings.InputAction.BACK);

        if (_state == PauseState.Closed)
        {
            if (pausePressed && @event.IsPressed() && @event.IsEcho() == false && CanOpen())
            {
                GetViewport().SetInputAsHandled();
                bool overridden = @event is InputEventKey && EscapeOverride != null && EscapeOverride();
                if (overridden == false)
                {
                    Open();
                }
            }
            return;
        }

        // While open, nothing else gets input.
        GetViewport().SetInputAsHandled();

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
            ConfirmOption();
        }
        else if (pausePressed || action == Settings.InputAction.BACK)
        {
            Resume();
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

    private void OnOptionMouseEntered(PauseOption option)
    {
        if (_state == PauseState.Open && IsOptionEnabled(option))
        {
            HoverOption(option);
        }
    }

    private void OnOptionGuiInput(MenuOptionLabel label, PauseOption option, InputEvent @event)
    {
        if (_state != PauseState.Open || IsOptionEnabled(option) == false)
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
}
