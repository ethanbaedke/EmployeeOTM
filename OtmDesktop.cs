using Godot;
using System.Threading.Tasks;

// The main scene: an old computer's desktop, with the whole game running in a window on it.
// The game has its own viewport, which it always sees as GAME_SIZE however big the window is.
// The effects and the pause menu are autoloads, so scenes can still be run on their own. They're moved into the game's
// viewport here, so they only cover the game. The CRT display stays outside, and covers the desktop too.
public partial class OtmDesktop : Control
{
    // Null when a scene is run on its own, without the desktop.
    public static OtmDesktop Instance { get; private set; } = null;

    private static readonly Vector2I GAME_SIZE = new Vector2I(1920, 1080);

    [Export]
    private PackedScene _gameScene;
    [Export]
    private RetroWindow _gameWindow;
    // Keeps running while the game is paused, since it's what passes input on to the pause menu.
    [Export]
    private SubViewportContainer _gameContainer;
    [Export]
    private SubViewport _gameViewport;

    // Seconds to zoom back out from the game to the desktop.
    [Export]
    private float _zoomOutDuration = 0.9f;

    private Node _game = null;
    private Tween _zoomTween = null;
    // Where the zoom is, or is on its way to.
    private bool _zoomedIn = false;
    // From 0, with the whole window showing, to 1, with the game covering the whole screen.
    private float _zoom = 0.0f;
    // Where the window sits when it isn't zoomed in on.
    private Vector2 _windowRestPosition;

    public float ZoomAmount => _zoom;

    // The window the game is in. Move, scale or rotate it for effects, but only while it isn't being zoomed.
    public RetroWindow GameWindow => _gameWindow;

    // Zooms in until the game covers the whole screen, hiding the window and the desktop. Stays until ZoomOut.
    public void ZoomIn(float duration)
    {
        StartZoom(true, duration);
    }

    // Zooms back out to show the window on the desktop. Does nothing if it's already out, or on its way.
    public void ZoomOut()
    {
        StartZoom(false, _zoomOutDuration);
    }

    // Throws the running game away and starts a new one, like reloading the main scene would without the desktop.
    public async Task ReloadGame()
    {
        OTMLogger.Instance.Info(this, "Reloading the game.");
        ZoomOut();
        if (_zoomTween != null && _zoomTween.IsRunning())
        {
            // The tree is paused when leaving from the pause menu.
            _zoomTween.SetPauseMode(Tween.TweenPauseMode.Process);
            await ToSignal(_zoomTween, Tween.SignalName.Finished);
        }

        _gameViewport.RemoveChild(_game);
        _game.QueueFree();
        _game = null;
        // Let the old game finish being freed before the new one starts, since they share the music banks.
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        StartGame();
    }

    public override void _Ready()
    {
        base._Ready();
        Instance = this;

        _windowRestPosition = _gameWindow.Position;
        _gameWindow.Resized += FitGameToWindow;
        GetViewport().SizeChanged += FitGameToWindow;
        FitGameToWindow();

        // The autoloads can't be moved while the tree is still being set up.
        Callable.From(FillGameViewport).CallDeferred();
    }

    public override void _ExitTree()
    {
        base._ExitTree();
        GetViewport().SizeChanged -= FitGameToWindow;
        Instance = null;
    }

    private void FillGameViewport()
    {
        // Before the game, like autoloads are, so the game still gets input first.
        MoveIntoGameViewport(OtmScreenEffects.Instance);
        MoveIntoGameViewport(OtmPauseMenu.Instance);
        StartGame();
    }

    private void MoveIntoGameViewport(Node node)
    {
        node.GetParent().RemoveChild(node);
        _gameViewport.AddChild(node);
    }

    private void StartGame()
    {
        _game = _gameScene.Instantiate();
        _gameViewport.AddChild(_game);
    }

    // Runs in real time, since a mini-game can end in slow motion.
    private void StartZoom(bool zoomIn, float duration)
    {
        if (zoomIn == _zoomedIn)
        {
            return;
        }

        _zoomedIn = zoomIn;
        _zoomTween?.Kill();
        _zoomTween = CreateTween().SetIgnoreTimeScale(true).SetTrans(Tween.TransitionType.Cubic).SetEase(Tween.EaseType.InOut);
        _zoomTween.TweenMethod(Callable.From<float>(SetZoom), _zoom, zoomIn ? 1.0f : 0.0f, duration);
    }

    private void SetZoom(float zoom)
    {
        _zoom = zoom;

        // Where the game is and how big it is, inside the window.
        Vector2 gameSize = _gameContainer.Size * _gameContainer.Scale;
        Vector2 gameCenter = _gameContainer.Position + gameSize / 2.0f;
        Vector2 screenSize = GetViewportRect().Size;
        float fullScale = Mathf.Min(screenSize.X / gameSize.X, screenSize.Y / gameSize.Y);

        // The window scales around its pivot, so make up for how far that moves the game.
        Vector2 pivot = _gameWindow.PivotOffset;
        float scale = Mathf.Lerp(1.0f, fullScale, zoom);
        Vector2 center = (_windowRestPosition + gameCenter).Lerp(screenSize / 2.0f, zoom);
        _gameWindow.Scale = Vector2.One * scale;
        _gameWindow.Position = center - pivot - (gameCenter - pivot) * scale;
    }

    // Fits the game inside the window without stretching it.
    private void FitGameToWindow()
    {
        Rect2 content = _gameWindow.GetContentRect();
        float fit = Mathf.Min(content.Size.X / GAME_SIZE.X, content.Size.Y / GAME_SIZE.Y);
        if (fit <= 0.0f)
        {
            return;
        }

        // Drawn big enough to cover the whole screen when zoomed in on, and scaled down to fit the window.
        float screenScale = GetViewport().GetFinalTransform().Scale.X;
        float resolution = Mathf.Max(1.0f, screenScale);
        _gameViewport.Size = (Vector2I)((Vector2)GAME_SIZE * resolution).Round();
        _gameViewport.Size2DOverride = GAME_SIZE;
        _gameViewport.Size2DOverrideStretch = true;

        _gameContainer.Size = _gameViewport.Size;
        _gameContainer.Scale = (Vector2)GAME_SIZE * fit / _gameContainer.Size;
        _gameContainer.Position = content.Position + (content.Size - (Vector2)GAME_SIZE * fit) / 2.0f;
    }
}
