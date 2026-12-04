using Godot;

/// <summary>
/// Mini-game camera that can zoom in on a target while slowing time.
///
/// Zoom is driven by a single progress value (0 = normal view, 1 = fully zoomed). From that
/// value we derive the zoom level, the time scale, and the camera position, so the three are
/// always in sync.
///
/// To make the camera appear to zoom *into* the target (rather than zoom then pan, or pan then
/// zoom), the camera position is not interpolated directly. Instead, the target's offset from the
/// center of the screen shrinks at the same rate the zoom grows, and the camera position is solved
/// from that offset. The target travels in a straight line on screen from where it started to the
/// center, arriving exactly when the zoom finishes. This is recomputed every frame from the
/// target's current position, so the camera follows a moving target.
///
/// Switching targets moves a focus point from the old target to the new one over time, without
/// touching zoom progress. Both targets are tracked live during the move, so the camera keeps
/// following whichever one it is leaving and lands on the new one even if it is moving.
/// </summary>
public partial class MiniGameCamera : Camera2D
{
    /// <summary>Zoom multiplier when fully zoomed in (2 = twice as close).</summary>
    [Export]
    private float _maxZoom = 2.0f;

    /// <summary>Engine time scale when fully zoomed in.</summary>
    [Export]
    private float _minTimeScale = 0.1f;

    /// <summary>Easing curve shape for ZoomIn and ZoomOut.</summary>
    [Export]
    private Tween.TransitionType _zoomTransition = Tween.TransitionType.Cubic;

    /// <summary>Ease direction for ZoomIn and ZoomOut. Out starts fast and slows down at the end.</summary>
    [Export]
    private Tween.EaseType _zoomEase = Tween.EaseType.Out;

    /// <summary>Easing curve shape for SwitchTarget.</summary>
    [Export]
    private Tween.TransitionType _switchTransition = Tween.TransitionType.Cubic;

    /// <summary>Ease direction for SwitchTarget.</summary>
    [Export]
    private Tween.EaseType _switchEase = Tween.EaseType.Out;

    private Vector2 _homePosition;
    private Vector2 _homeZoom;

    // Zoom state.
    private float _progress;
    private Tween _zoomTween;

    // Ease-out state for SetZoomForTimeRemaining when the estimate jumps away.
    private Tween _releaseTween;
    private float _releaseProgress;
    private float _lastDesiredProgress;

    // The current target (the destination, while switching).
    private Node2D _target;
    private Vector2 _lastTargetPosition;

    // Switch state. While _switchProgress < 1, the focus point blends from the previous focus to _target.
    private Node2D _switchFrom;
    private Vector2 _lastSwitchFromPosition;
    private float _switchProgress = 1.0f;
    private Tween _switchTween;

    public bool IsZoomed => _progress > 0.0f;

    public bool IsSwitching => _switchProgress < 1.0f;

    public override void _Ready()
    {
        _homePosition = GlobalPosition;
        _homeZoom = Zoom;
    }

    public override void _Process(double delta)
    {
        if (IsZoomed)
        {
            ApplyProgress();
        }
    }

    public override void _ExitTree()
    {
        // Never leave the game in slow motion if the mini-game ends mid-zoom.
        if (IsZoomed)
        {
            Engine.TimeScale = 1.0;
        }
    }

    /// <summary>
    /// Zooms in on the target over the given duration in real (unscaled) seconds, slowing time as it goes.
    /// The camera keeps following the target until it zooms back out. If the camera is already zoomed
    /// on a different target, it also moves to the new target over the same duration.
    /// </summary>
    public void ZoomIn(Node2D target, float duration)
    {
        if (target == null)
        {
            OTMLogger.Instance.Warn(this, "ZoomIn called with a null target. Ignoring.");
            return;
        }

        KillTween(ref _releaseTween);

        if (IsZoomed)
        {
            if (target != _target)
            {
                StartSwitch(target, duration);
            }
        }
        else
        {
            SetTargetImmediate(target);
        }

        TweenProgressTo(1.0f, duration);
    }

    /// <summary>
    /// Zooms back out to the normal view over the given duration in real (unscaled) seconds, returning time to normal.
    /// </summary>
    public void ZoomOut(float duration)
    {
        KillTween(ref _releaseTween);

        if (!IsZoomed)
        {
            return;
        }

        TweenProgressTo(0.0f, duration);
    }

    /// <summary>
    /// Moves the camera from its current target to a new one over the given duration in real (unscaled)
    /// seconds. Zoom and time scale are not affected. Meant to be used while zoomed in.
    /// </summary>
    public void SwitchTarget(Node2D target, float duration)
    {
        if (target == null)
        {
            OTMLogger.Instance.Warn(this, "SwitchTarget called with a null target. Ignoring.");
            return;
        }

        if (!IsZoomed)
        {
            OTMLogger.Instance.Warn(this, "SwitchTarget called while not zoomed in. The new target will be used by the next zoom.");
            SetTargetImmediate(target);
            return;
        }

        if (target == _target)
        {
            return;
        }

        StartSwitch(target, duration);
    }

    /// <summary>
    /// Sets zoom progress directly, for zooms driven by game state every frame instead of by time.
    /// Cancels any running ZoomIn or ZoomOut. Progress is clamped to 0 to 1. A different target
    /// is snapped to instantly, not moved to.
    /// </summary>
    public void SetZoomProgress(Node2D target, float progress)
    {
        KillTween(ref _releaseTween);
        SetDrivenProgress(target, progress);
    }

    /// <summary>
    /// Drives zoom toward an upcoming moment (for example a ball hitting the ground). Call it every frame with
    /// the latest estimate of how much game time is left before that moment.
    ///
    /// The zoom lasts zoomDuration real seconds and reaches full zoom holdDuration real seconds before the
    /// moment, then holds there. It starts fast and slows down as it goes, by the same factor time slows,
    /// as if the zoom itself were affected by the time scale.
    ///
    /// If the estimate jumps so that less zoom is wanted (for example the ball is knocked back up), the camera
    /// eases out over releaseDuration real seconds instead of snapping, and picks the zoom back up once the
    /// estimate catches up.
    ///
    /// All durations are in real (unscaled) seconds.
    /// </summary>
    public void SetZoomForTimeRemaining(Node2D target, float gameTimeRemaining, float zoomDuration, float holdDuration, float releaseDuration)
    {
        // The hold happens entirely at full zoom, so it passes at the minimum time scale.
        float gameTimeUntilFullZoom = gameTimeRemaining - (Mathf.Max(holdDuration, 0.0f) * _minTimeScale);
        float desired = GetProgressForTimeRemaining(gameTimeUntilFullZoom, zoomDuration);
        _lastDesiredProgress = desired;

        bool releasing = _releaseTween != null && _releaseTween.IsValid();
        if (releasing && desired >= _releaseProgress)
        {
            // The estimate has caught up with the ease out. Follow the estimate again.
            KillTween(ref _releaseTween);
            releasing = false;
        }
        else if (!releasing && desired < _progress && releaseDuration > 0.0f)
        {
            StartRelease(releaseDuration);
            releasing = true;
        }

        float progress = releasing ? Mathf.Max(desired, _releaseProgress) : desired;
        SetDrivenProgress(target, progress);
    }

    private void SetDrivenProgress(Node2D target, float progress)
    {
        KillTween(ref _zoomTween);

        if (target != null && target != _target)
        {
            SetTargetImmediate(target);
        }

        SetProgress(progress);
    }

    private void StartRelease(float duration)
    {
        KillTween(ref _releaseTween);

        _releaseProgress = _progress;
        _releaseTween = CreateTween();
        _releaseTween.SetIgnoreTimeScale(true);
        _releaseTween.TweenMethod(Callable.From<float>(SetReleaseProgress), _progress, 0.0f, duration)
            .SetTrans(_zoomTransition)
            .SetEase(_zoomEase);
    }

    private void SetReleaseProgress(float progress)
    {
        _releaseProgress = progress;
        SetProgress(Mathf.Max(_lastDesiredProgress, progress));
    }

    private float GetProgressForTimeRemaining(float gameTimeRemaining, float realDuration)
    {
        if (gameTimeRemaining <= 0.0f)
        {
            return 1.0f;
        }

        if (realDuration <= 0.0f)
        {
            return 0.0f;
        }

        // Progress rises linearly in game time over a window W: p = 1 - gameTimeRemaining / W.
        // Since time slows as progress rises, the zoom moves fast at first and slows down in real time by the
        // same factor the time scale drops (1 / m), as if the zoom itself were affected by the time scale.
        //
        // W is chosen so the zoom takes realDuration real seconds. With time scale s(p) = 1 - (1 - m) * p,
        // real time is dp * W / s(p), and integrating p from 0 to 1 gives
        //     realDuration = W * ln(1 / m) / (1 - m).
        float m = Mathf.Max(_minTimeScale, 0.001f);
        float realPerGame = Mathf.Abs(1.0f - m) < 0.0001f ? 1.0f : Mathf.Log(1.0f / m) / (1.0f - m);
        float gameWindow = realDuration / realPerGame;

        return Mathf.Clamp(1.0f - (gameTimeRemaining / gameWindow), 0.0f, 1.0f);
    }

    /// <summary>Instantly returns to the normal view and normal time.</summary>
    public void ResetZoom()
    {
        KillTween(ref _zoomTween);
        KillTween(ref _releaseTween);
        SetProgress(0.0f);
    }

    private void SetTargetImmediate(Node2D target)
    {
        KillTween(ref _switchTween);
        _switchFrom = null;
        _switchProgress = 1.0f;

        _target = target;
        _lastTargetPosition = target.GlobalPosition;
    }

    private void StartSwitch(Node2D target, float duration)
    {
        if (IsSwitching)
        {
            // Interrupting a switch: start from wherever the focus is right now so there is no jump.
            // That point is fixed, since it sits between two targets rather than on one.
            _lastSwitchFromPosition = GetFocusPosition();
            _switchFrom = null;
        }
        else
        {
            // Refresh the current target's last known position before it becomes the starting point.
            GetFocusPosition();
            _switchFrom = _target;
            _lastSwitchFromPosition = _lastTargetPosition;
        }

        _target = target;
        _lastTargetPosition = target.GlobalPosition;

        KillTween(ref _switchTween);

        if (duration <= 0.0f)
        {
            SetSwitchProgress(1.0f);
            return;
        }

        _switchProgress = 0.0f;
        _switchTween = CreateTween();
        _switchTween.SetIgnoreTimeScale(true);
        _switchTween.TweenMethod(Callable.From<float>(SetSwitchProgress), 0.0f, 1.0f, duration)
            .SetTrans(_switchTransition)
            .SetEase(_switchEase);
    }

    private void SetSwitchProgress(float progress)
    {
        _switchProgress = Mathf.Clamp(progress, 0.0f, 1.0f);

        if (!IsSwitching)
        {
            _switchFrom = null;
        }

        ApplyProgress();
    }

    private void TweenProgressTo(float to, float duration)
    {
        KillTween(ref _zoomTween);

        if (duration <= 0.0f)
        {
            SetProgress(to);
            return;
        }

        _zoomTween = CreateTween();
        _zoomTween.SetIgnoreTimeScale(true);
        _zoomTween.TweenMethod(Callable.From<float>(SetProgress), _progress, to, duration)
            .SetTrans(_zoomTransition)
            .SetEase(_zoomEase);
    }

    private static void KillTween(ref Tween tween)
    {
        if (tween != null && tween.IsValid())
        {
            tween.Kill();
        }

        tween = null;
    }

    private void SetProgress(float progress)
    {
        _progress = Mathf.Clamp(progress, 0.0f, 1.0f);
        ApplyProgress();

        if (!IsZoomed)
        {
            KillTween(ref _switchTween);
            _switchFrom = null;
            _switchProgress = 1.0f;
            _target = null;
        }
    }

    private void ApplyProgress()
    {
        if (!IsZoomed)
        {
            Zoom = _homeZoom;
            GlobalPosition = _homePosition;
            Engine.TimeScale = 1.0;
            return;
        }

        // Geometric interpolation so the zoom feels like a constant rate rather than slowing at the end.
        // Easing over time comes from the zoom tween.
        float zoomFactor = Mathf.Pow(_maxZoom, _progress);
        Vector2 zoom = _homeZoom * zoomFactor;

        // The focus point's on-screen offset from center (in pixels) shrinks linearly with progress,
        // reaching zero (centered) at full zoom. Solve the camera center from that offset.
        Vector2 focusPosition = GetFocusPosition();
        Vector2 homeScreenOffset = (focusPosition - _homePosition) * _homeZoom;
        Vector2 screenOffset = homeScreenOffset * (1.0f - _progress);
        Vector2 center = focusPosition - screenOffset / zoom;

        Zoom = zoom;
        GlobalPosition = ClampToLimits(center, zoom);
        Engine.TimeScale = Mathf.Lerp(1.0f, _minTimeScale, _progress);
    }

    /// <summary>The world point the camera zooms toward: the target, or a blend of two targets while switching.</summary>
    private Vector2 GetFocusPosition()
    {
        Vector2 targetPosition = TrackNode(ref _target, ref _lastTargetPosition);

        if (!IsSwitching)
        {
            return targetPosition;
        }

        Vector2 fromPosition = TrackNode(ref _switchFrom, ref _lastSwitchFromPosition);
        return fromPosition.Lerp(targetPosition, _switchProgress);
    }

    /// <summary>Returns the node's current position, or its last known position if it has been freed.</summary>
    private Vector2 TrackNode(ref Node2D node, ref Vector2 lastPosition)
    {
        if (node == null)
        {
            return lastPosition;
        }

        if (IsInstanceValid(node))
        {
            lastPosition = node.GlobalPosition;
        }
        else
        {
            OTMLogger.Instance.Warn(this, "A camera target was freed while in use. Holding on its last position.");
            node = null;
        }

        return lastPosition;
    }

    /// <summary>Keeps the visible area inside the camera's limits so the zoom never shows outside the level.</summary>
    private Vector2 ClampToLimits(Vector2 center, Vector2 zoom)
    {
        Vector2 halfView = GetViewportRect().Size * 0.5f / zoom;

        return new Vector2(
            ClampAxis(center.X, LimitLeft + halfView.X, LimitRight - halfView.X),
            ClampAxis(center.Y, LimitTop + halfView.Y, LimitBottom - halfView.Y));
    }

    private static float ClampAxis(float value, float min, float max)
    {
        // If the view is larger than the limits on this axis, center it between them.
        return min > max ? (min + max) * 0.5f : Mathf.Clamp(value, min, max);
    }
}
