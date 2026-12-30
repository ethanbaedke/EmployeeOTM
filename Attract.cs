using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

public partial class Attract : Node2D
{
    public enum MenuOption
    {
        SingleGame,
        Tournament,
        Settings,
        Quit,
    }

    // Background mini-games are picked from this scene's lists.
    private const string MINI_GAME_SELECTION_SCENE_PATH = "res://ui/mini_game_selection.tscn";

    [Export]
    private CanvasLayer _menuLayer;
    // Ordered to match MenuOption.
    [Export]
    private MenuOptionLabel[] _optionLabels = new MenuOptionLabel[4];
    // Holds the main menu, and turns into other menus.
    [Export]
    private RetroWindow _menuWindow;
    [Export]
    private Label _menuWindowTitle;
    // The main menu, inside the window.
    [Export]
    private Control _mainMenu;
    // Real-time seconds for one menu to fade out of the window, and for the next to fade in.
    [Export]
    private float _menuFadeDuration = 0.15f;
    // Real-time seconds for the window to resize from one menu to the next.
    [Export]
    private float _menuResizeDuration = 0.35f;
    [Export]
    private CanvasLayer _footageLayer;
    [Export]
    private TextureRect _footageView;
    // Covers the footage while switching mini-games.
    [Export]
    private ColorRect _footageFade;
    // Real-time seconds each background mini-game plays before switching.
    [Export]
    private float _footageMiniGameDuration = 10.0f;
    // Real-time seconds for each half of the fade between mini-games.
    [Export]
    private float _footageFadeDuration = 0.25f;
    // The background mini-game runs here, isolated from the rest of the game.
    [Export]
    private SubViewport _footageViewport;

    [Signal]
    private delegate void OptionConfirmedEventHandler(int option);

    private MenuOption _selectedOption = MenuOption.SingleGame;
    private bool _inputEnabled = false;
    private StickPressTracker _stickPresses = new StickPressTracker();
    // Null while the window shows the main menu.
    private Control _openMenu = null;
    // The window as it is for the main menu.
    private Rect2 _mainMenuWindowRect;
    private string _mainMenuTitle;
    // Whether the window is animating from one menu to another.
    private bool _switchingMenu = false;

    // Scene paths grouped by mini-game type, so map variants of the same mini-game count as one.
    private Dictionary<Type, List<string>> _footageMiniGamePaths = new Dictionary<Type, List<string>>();
    private List<Type> _footageMiniGameTypes = new List<Type>();
    private Type _lastFootageMiniGameType = null;
    private MiniGame _footageMiniGame = null;
    private MatchData _footageMatchData = null;
    private Tween _footageFadeTween = null;
    // Incremented whenever the footage loop starts or stops, so a stale loop knows to exit.
    private int _footageLoopId = 0;

    // Waits for the user to confirm a menu option.
    public async Task<MenuOption> GetMenuSelection()
    {
        OTMLogger.Instance.Info(this, "Waiting for menu selection.");

        _inputEnabled = true;
        Variant[] returnValues = await ToSignal(this, SignalName.OptionConfirmed);
        MenuOption option = (MenuOption)returnValues[0].AsInt32();

        OTMLogger.Instance.Info(this, $"Menu option {option} selected.");
        return option;
    }

    // Turns the window into the given menu, whose size is its minimum size. The menu that was there is freed,
    // unless it's the main menu.
    public async Task OpenMenu(Control menu, string title)
    {
        if (_openMenu == null)
        {
            _mainMenuWindowRect = _menuWindow.GetRect();
            _mainMenuTitle = _menuWindowTitle.Text;
        }
        Control previousMenu = _openMenu;
        _openMenu = menu;
        menu.Visible = false;
        _menuWindow.AddChild(menu);

        Vector2 menuSize = menu.GetCombinedMinimumSize();
        menu.Position = _menuWindow.GetContentRect().Position;
        menu.Size = menuSize;
        // Menus can change size while they're open.
        menu.MinimumSizeChanged += () => OnMenuSizeChanged(menu);

        await SwitchMenu(previousMenu ?? _mainMenu, menu, title, GetMenuWindowRect(menuSize), false);
        previousMenu?.QueueFree();
    }

    // Fits the window to a menu of the given size, keeping it centered with its bottom edge in place.
    private Rect2 GetMenuWindowRect(Vector2 menuSize)
    {
        Vector2 windowSize = _menuWindow.GetSizeForContent(menuSize);
        Vector2 windowPosition = new Vector2(_mainMenuWindowRect.GetCenter().X - windowSize.X / 2.0f, _mainMenuWindowRect.End.Y - windowSize.Y).Round();
        return new Rect2(windowPosition, windowSize);
    }

    // Follows the menu's size right away, so a menu can animate the window by animating its own minimum size.
    private void OnMenuSizeChanged(Control menu)
    {
        if (menu != _openMenu || _switchingMenu)
        {
            return;
        }

        menu.Size = menu.GetCombinedMinimumSize();
        Rect2 windowRect = GetMenuWindowRect(menu.Size);
        _menuWindow.Position = windowRect.Position;
        _menuWindow.Size = windowRect.Size;
    }

    // Turns the window back into the main menu, and frees the menu that was there.
    // Instant skips the animation, for when the attract screen can't be seen.
    public async Task CloseMenu(bool instant = false)
    {
        Control previousMenu = _openMenu;
        _openMenu = null;
        await SwitchMenu(previousMenu, _mainMenu, _mainMenuTitle, _mainMenuWindowRect, instant);
        previousMenu.QueueFree();
    }

    // Fades out the menu in the window, resizes the window, then fades in the next menu.
    private async Task SwitchMenu(Control from, Control to, string title, Rect2 windowRect, bool instant)
    {
        _switchingMenu = true;
        if (instant == false)
        {
            // Ignore time scale, since the footage can be in slow motion.
            Tween fadeOut = CreateTween().SetIgnoreTimeScale(true).SetParallel(true);
            fadeOut.TweenProperty(from, "modulate:a", 0.0f, _menuFadeDuration);
            fadeOut.TweenProperty(_menuWindowTitle, "modulate:a", 0.0f, _menuFadeDuration);
            await ToSignal(fadeOut, Tween.SignalName.Finished);
        }
        // Hidden menus don't notice the mouse.
        from.Visible = false;

        if (instant == false)
        {
            Tween resize = CreateTween().SetIgnoreTimeScale(true).SetParallel(true).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            resize.TweenProperty(_menuWindow, "position", windowRect.Position, _menuResizeDuration);
            resize.TweenProperty(_menuWindow, "size", windowRect.Size, _menuResizeDuration);
            await ToSignal(resize, Tween.SignalName.Finished);
        }
        _menuWindow.Position = windowRect.Position;
        _menuWindow.Size = windowRect.Size;

        _menuWindowTitle.Text = title;
        to.Visible = true;
        if (instant == false)
        {
            to.Modulate = Colors.Transparent;
            Tween fadeIn = CreateTween().SetIgnoreTimeScale(true).SetParallel(true);
            fadeIn.TweenProperty(to, "modulate", Colors.White, _menuFadeDuration);
            fadeIn.TweenProperty(_menuWindowTitle, "modulate:a", 1.0f, _menuFadeDuration);
            await ToSignal(fadeIn, Tween.SignalName.Finished);
        }
        to.Modulate = Colors.White;
        _menuWindowTitle.Modulate = Colors.White;
        _switchingMenu = false;
    }

    public void ShowAttract()
    {
        OTMLogger.Instance.Info(this, "Showing attract screen.");
        _menuLayer.Visible = true;
        _footageLayer.Visible = true;
        RunFootageLoop();
    }

    public void HideAttract()
    {
        OTMLogger.Instance.Info(this, "Hiding attract screen.");
        _menuLayer.Visible = false;
        _footageLayer.Visible = false;
        StopFootageLoop();
    }

    // Plays random mini-games one after another, fading between them, until the loop is stopped.
    private async void RunFootageLoop()
    {
        StopFootageLoop();
        int loopId = _footageLoopId;

        await StartFootageMiniGame();

        while (true)
        {
            await ToSignal(GetTree().CreateTimer(_footageMiniGameDuration, ignoreTimeScale: true), SceneTreeTimer.SignalName.Timeout);
            if (loopId != _footageLoopId)
            {
                return;
            }

            await FadeFootage(1.0f);
            if (loopId != _footageLoopId)
            {
                return;
            }

            await StartFootageMiniGame();

            await FadeFootage(0.0f);
            if (loopId != _footageLoopId)
            {
                return;
            }
        }
    }

    private void StopFootageLoop()
    {
        _footageLoopId++;

        // Finish any running fade so the loop waiting on it can exit.
        if (_footageFadeTween != null && _footageFadeTween.IsValid() && _footageFadeTween.IsRunning())
        {
            _footageFadeTween.CustomStep(_footageFadeDuration);
        }
        SetFootageFadeAlpha(0.0f);

        StopFootageMiniGame();
    }

    private async Task FadeFootage(float targetAlpha)
    {
        _footageFadeTween = CreateTween().SetIgnoreTimeScale(true);
        _footageFadeTween.TweenProperty(_footageFade, "modulate:a", targetAlpha, _footageFadeDuration);
        await ToSignal(_footageFadeTween, Tween.SignalName.Finished);
    }

    private void SetFootageFadeAlpha(float alpha)
    {
        Color modulate = _footageFade.Modulate;
        modulate.A = alpha;
        _footageFade.Modulate = modulate;
    }

    // Reads every mini-game listed on the mini-game selection scene, so its lists control what shows here.
    // Only paths are kept, so the scenes aren't held in memory while unused.
    private void LoadFootageMiniGamePaths()
    {
        PackedScene selectionScene = GD.Load<PackedScene>(MINI_GAME_SELECTION_SCENE_PATH);
        // Never added to the tree, so its _Ready logic doesn't run.
        MiniGameSelection selection = selectionScene.Instantiate<MiniGameSelection>();
        foreach (Godot.Collections.Array<PackedScene> variants in selection.AllMiniGameScenes)
        {
            foreach (PackedScene scene in variants)
            {
                // Instantiate once to learn the mini-game's type. It never enters the tree.
                Node instance = scene.Instantiate();
                Type miniGameType = instance.GetType();
                instance.Free();

                if (miniGameType.IsAssignableTo(typeof(MiniGame)) == false)
                {
                    OTMLogger.Instance.Error(this, $"{scene.ResourcePath} is not a mini-game. Skipping it for background footage.");
                    continue;
                }

                if (_footageMiniGamePaths.TryGetValue(miniGameType, out List<string> paths) == false)
                {
                    paths = new List<string>();
                    _footageMiniGamePaths[miniGameType] = paths;
                    _footageMiniGameTypes.Add(miniGameType);
                }
                if (paths.Contains(scene.ResourcePath) == false)
                {
                    paths.Add(scene.ResourcePath);
                }
            }
        }
        selection.Free();

        if (_footageMiniGameTypes.Count == 0)
        {
            OTMLogger.Instance.Error(this, "No mini-games found for background footage.");
        }
    }

    private async Task StartFootageMiniGame()
    {
        StopFootageMiniGame();

        if (_footageMiniGameTypes.Count == 0)
        {
            return;
        }

        // Pick a random mini-game other than the last one (unless it's the only one), then a random map variant of it.
        List<Type> candidateTypes = _footageMiniGameTypes.FindAll(type => type != _lastFootageMiniGameType);
        if (candidateTypes.Count == 0)
        {
            candidateTypes = _footageMiniGameTypes;
        }
        Type miniGameType = candidateTypes[GD.RandRange(0, candidateTypes.Count - 1)];
        _lastFootageMiniGameType = miniGameType;
        List<string> variantPaths = _footageMiniGamePaths[miniGameType];
        string scenePath = variantPaths[GD.RandRange(0, variantPaths.Count - 1)];
        OTMLogger.Instance.Info(this, $"Starting background mini-game {scenePath}.");

        _footageMatchData = new MatchData();
        _footageMatchData.Employees = GameManager.FillWithAIEmployees(new Godot.Collections.Array<EmployeeData>());

        PackedScene scene = GD.Load<PackedScene>(scenePath);
        // Sound effects can't be told apart by viewport, so mute them all while background footage plays.
        OtmAudioManager.Instance.SoundEffectsMuted = true;

        _footageMiniGame = scene.Instantiate<MiniGame>();
        _footageMiniGame.EnableAttractMode();
        _footageViewport.AddChild(_footageMiniGame);
        _footageMiniGame.InitializeMiniGame(_footageMatchData);
        // Skips the tutorial and countdown. The mini-game never ends on its own; the loop replaces it.
        await _footageMiniGame.StartMiniGame();
    }

    private void StopFootageMiniGame()
    {
        if (_footageMiniGame == null)
        {
            return;
        }

        // Take it out of the tree right away so it stops processing this frame.
        _footageViewport.RemoveChild(_footageMiniGame);
        _footageMiniGame.QueueFree();
        _footageMiniGame = null;

        OtmAudioManager.Instance.SoundEffectsMuted = false;

        FreeFootageMatchData();
    }

    // Employee data and match data are never in the tree, so they must be freed by hand.
    private void FreeFootageMatchData()
    {
        if (_footageMatchData == null)
        {
            return;
        }

        foreach (EmployeeData data in _footageMatchData.Employees)
        {
            data.Free();
        }
        _footageMatchData.Free();
        _footageMatchData = null;
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        // The mini-game is freed with the tree, but its match data is not.
        FreeFootageMatchData();
    }

    private void HighlightOption(MenuOption option)
    {
        _selectedOption = option;
        for (int i = 0; i < _optionLabels.Length; i++)
        {
            _optionLabels[i].SetHighlighted(i == (int)option);
        }
    }

    // Highlights an option the player moved to, with a sound if it's a different one.
    private void HoverOption(MenuOption option)
    {
        if (option != _selectedOption)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll, ignoreMute: true);
        }
        HighlightOption(option);
    }

    private void MoveSelection(int direction)
    {
        int index = Mathf.Clamp((int)_selectedOption + direction, 0, _optionLabels.Length - 1);
        HoverOption((MenuOption)index);
    }

    private void ConfirmOption()
    {
        _inputEnabled = false;
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect, ignoreMute: true);
        EmitSignal(SignalName.OptionConfirmed, (int)_selectedOption);
    }

    public override void _Ready()
    {
        base._Ready();

        _footageView.Texture = _footageViewport.GetTexture();
        LoadFootageMiniGamePaths();
        ShowAttract();

        if (_optionLabels.Length != Enum.GetValues<MenuOption>().Length)
        {
            OTMLogger.Instance.Error(this, "Option label count does not match the number of menu options.");
            return;
        }

        for (int i = 0; i < _optionLabels.Length; i++)
        {
            MenuOption option = (MenuOption)i;
            MenuOptionLabel label = _optionLabels[i];
            label.MouseEntered += () => OnOptionMouseEntered(option);
            label.GuiInput += (InputEvent @event) => OnOptionGuiInput(label, option, @event);
        }

        HighlightOption(MenuOption.SingleGame);
    }

    public override void _Input(InputEvent @event)
    {
        base._Input(@event);

        if (_inputEnabled == false)
        {
            return;
        }

        // Mouse input is handled by each label.
        if (@event is InputEventMouseMotion || @event is InputEventMouseButton)
        {
            return;
        }

        // Get the device and the action pressed. Mappings come from settings so remapped controls work here too.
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

        if (action == Settings.InputAction.MOVE_LEFT)
        {
            MoveSelection(-1);
        }
        else if (action == Settings.InputAction.MOVE_RIGHT)
        {
            MoveSelection(1);
        }
        else if (action == Settings.InputAction.JUMP || action == Settings.InputAction.CONFIRM)
        {
            // Eat the press so it doesn't also join a player in the lobby.
            GetViewport().SetInputAsHandled();
            ConfirmOption();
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

    private void OnOptionMouseEntered(MenuOption option)
    {
        if (_inputEnabled)
        {
            HoverOption(option);
        }
    }

    private void OnOptionGuiInput(MenuOptionLabel label, MenuOption option, InputEvent @event)
    {
        if (_inputEnabled == false)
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
