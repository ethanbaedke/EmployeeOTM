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
///
/// Shake is driven by a single force value (0 to 1). Mini-games raise it with AddForce, and it falls
/// back to the ambient force over time. At a force of 0 the camera only sways (slow, barely visible
/// movement that keeps the scene alive), and as force rises it blends into a full shake. Distance,
/// tilt and speed all come from the force, and the noise is read along one continuous path, so the
/// sway flows into a triggered shake and back with no jumps. Shake runs in real time, so it is unaffected by slow motion.
///
/// The shake is applied to the viewport's canvas transform on top of what Camera2D sets, instead of
/// to the camera node. That keeps it out of the zoom and position logic, and means rotating it never
/// rotates the camera's children (some mini-games put colliders under the camera). The shake is kept
/// small enough that the view never shows past the camera's limits.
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

    /// <summary>
    /// Shake force when nothing else is shaking the camera (0 to 1). At 0 the camera only sways.
    /// Mini-games can change it with SetAmbientForce.
    /// </summary>
    [ExportGroup("Shake")]
    [Export(PropertyHint.Range, "0,1,0.01")]
    private float _ambientForce = 0.0f;

    /// <summary>Largest sway offset in screen pixels, at a force of 0. The gentle movement that is always there.</summary>
    [Export]
    private float _swayDistance = 3.0f;

    /// <summary>Largest sway tilt in degrees, at a force of 0.</summary>
    [Export]
    private float _swayRotationDegrees = 0.1f;

    /// <summary>
    /// How fast the sway moves at a force of 0 when the mini-game starts, in noise units per real second
    /// (about one drift per unit). It builds to the end speed as SwayProgress goes from 0 to 1.
    /// </summary>
    [Export]
    private float _swayStartSpeed = 0.1f;

    /// <summary>How fast the sway moves at a force of 0 once SwayProgress reaches 1, in noise units per real second.</summary>
    [Export]
    private float _swayEndSpeed = 0.2f;

    /// <summary>Largest shake offset in screen pixels, reached at a force of 1.</summary>
    [Export]
    private float _maxShakeDistance = 24.0f;

    /// <summary>Largest shake tilt in degrees, reached at a force of 1.</summary>
    [Export]
    private float _maxShakeRotationDegrees = 1.0f;

    /// <summary>How fast the shake moves at a force of 1, in noise units per real second.</summary>
    [Export]
    private float _maxShakeSpeed = 12.0f;

    /// <summary>How much force is lost per real second as it falls back to the ambient force.</summary>
    [Export]
    private float _forceDecayPerSecond = 1.0f;

    /// <summary>
    /// Distance and tilt blend from the sway to the full shake by force raised to this power. Above 1,
    /// small forces stay subtle and large ones ramp up quickly. Speed blends linearly with force.
    /// </summary>
    [Export]
    private float _shakeForceExponent = 2.0f;

    // Rows of the noise read for each shake channel, far enough apart to be unrelated.
    private const float ShakeNoiseRowX = 0.0f;
    private const float ShakeNoiseRowY = 100.0f;
    private const float ShakeNoiseRowRotation = 200.0f;

    // Longest real frame time the shake will step through at once, so a hitch doesn't skip ahead.
    private const float MaxShakeStep = 0.1f;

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

    // Shake state. The phase is how far along the noise the shake has travelled.
    private FastNoiseLite _shakeNoise;
    private float _force;
    private float _shakePhase;
    private ulong _lastShakeTicks;
    private float _swayProgress;

    public bool IsZoomed => _progress > 0.0f;

    public bool IsSwitching => _switchProgress < 1.0f;

    /// <summary>The current shake force (0 to 1), including the ambient force.</summary>
    public float ShakeForce => _force;

    /// <summary>The force the shake falls back to when nothing else is shaking the camera.</summary>
    public float AmbientForce => _ambientForce;

    /// <summary>
    /// Moves the sway speed from its start speed (0) to its end speed (1). Clamped to 0 to 1.
    /// MiniGame sets this from its progress through the average game time.
    /// </summary>
    public float SwayProgress
    {
        get => _swayProgress;
        set => _swayProgress = Mathf.Clamp(value, 0.0f, 1.0f);
    }

    public override void _Ready()
    {
        _homePosition = GlobalPosition;
        _homeZoom = Zoom;

        _shakeNoise = new FastNoiseLite
        {
            NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
            FractalType = FastNoiseLite.FractalTypeEnum.None,
            Frequency = 1.0f,
            Seed = (int)GD.Randi(),
        };

        _ambientForce = Mathf.Clamp(_ambientForce, 0.0f, 1.0f);
        _force = _ambientForce;
    }

    public override void _Process(double delta)
    {
        if (IsZoomed)
        {
            ApplyProgress();
        }

        UpdateShake();
        ApplyShake();
    }

    public override void _Notification(int what)
    {
        base._Notification(what);

        // Camera2D resets the canvas transform whenever the camera moves, which would drop the shake
        // until the next _Process (for example when a mini-game moves the camera after it has processed).
        if (what == NotificationTransformChanged)
        {
            ApplyShake();
        }
    }

    public override void _ExitTree()
    {
        // Never leave the game in slow motion if the mini-game ends mid-zoom.
        if (IsZoomed)
        {
            Engine.TimeScale = 1.0;
        }

        // Don't leave the last shake baked into the canvas transform.
        if (IsCurrent())
        {
            ForceUpdateScroll();
        }
    }

    /// <summary>
    /// Adds to the shake force, which is capped at 1. The force then falls back to the ambient force
    /// over time, so repeated calls build up a stronger, faster shake.
    /// </summary>
    public void AddForce(float amount)
    {
        if (amount < 0.0f)
        {
            OTMLogger.Instance.Warn(this, $"AddForce called with a negative amount ({amount}). Ignoring.");
            return;
        }

        _force = Mathf.Min(_force + amount, 1.0f);
    }

    /// <summary>
    /// Sets the force the shake falls back to (0 to 1). The shake moves to the new ambient force at the
    /// normal decay rate rather than jumping to it.
    /// </summary>
    public void SetAmbientForce(float force)
    {
        _ambientForce = Mathf.Clamp(force, 0.0f, 1.0f);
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
            ApplyShake();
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

        // Setting zoom resets the canvas transform, and zoom tweens run after _Process, so put the shake back.
        ApplyShake();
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

    /// <summary>Moves the force toward the ambient force and advances along the noise, in real time.</summary>
    private void UpdateShake()
    {
        ulong now = Time.GetTicksUsec();
        float realDelta = _lastShakeTicks == 0 ? 0.0f : (now - _lastShakeTicks) / 1000000.0f;
        _lastShakeTicks = now;
        realDelta = Mathf.Min(realDelta, MaxShakeStep);

        _force = Mathf.MoveToward(_force, _ambientForce, _forceDecayPerSecond * realDelta);

        // The phase is advanced by speed each frame rather than computed as time * speed, so changing
        // the speed changes how fast the shake moves without jumping to a different point in the noise.
        float swaySpeed = Mathf.Lerp(_swayStartSpeed, _swayEndSpeed, _swayProgress);
        _shakePhase += Mathf.Lerp(swaySpeed, _maxShakeSpeed, _force) * realDelta;
    }

    /// <summary>Applies the current shake on top of the canvas transform Camera2D sets.</summary>
    private void ApplyShake()
    {
        if (_shakeNoise == null || !IsInsideTree() || !IsCurrent())
        {
            return;
        }

        // Reset the canvas transform to the unshaken view so the shake is never applied twice.
        ForceUpdateScroll();

        float blend = Mathf.Pow(_force, _shakeForceExponent);
        float distance = Mathf.Lerp(_swayDistance, _maxShakeDistance, blend);
        float rotationDegrees = Mathf.Lerp(_swayRotationDegrees, _maxShakeRotationDegrees, blend);
        if (distance <= 0.0f && rotationDegrees <= 0.0f)
        {
            return;
        }

        Vector2 offset = new Vector2(
            _shakeNoise.GetNoise2D(_shakePhase, ShakeNoiseRowX),
            _shakeNoise.GetNoise2D(_shakePhase, ShakeNoiseRowY)) * distance;
        float angle = _shakeNoise.GetNoise2D(_shakePhase, ShakeNoiseRowRotation) * Mathf.DegToRad(rotationDegrees);

        FitShakeToLimits(ref offset, ref angle);

        // Tilt around the center of the screen, then offset. Both are in screen space, so the shake
        // looks the same size whether or not the camera is zoomed.
        Viewport viewport = GetViewport();
        Vector2 screenCenter = GetViewportRect().Size * 0.5f;
        Transform2D shake = new Transform2D(angle, screenCenter + offset) * new Transform2D(0.0f, -screenCenter);
        viewport.CanvasTransform = shake * viewport.CanvasTransform;
    }

    /// <summary>
    /// Shrinks the tilt and then the offset as needed so the shaken view stays inside the camera's limits.
    /// Offset is in screen pixels and angle is in radians.
    /// </summary>
    private void FitShakeToLimits(ref Vector2 offset, ref float angle)
    {
        Vector2 zoom = Zoom;
        Vector2 halfView = GetViewportRect().Size * 0.5f / zoom;
        Vector2 center = GetScreenCenterPosition();

        // World space room between the unshaken view and the limits, on the tighter side of each axis.
        Vector2 room = new Vector2(
            Mathf.Max(0.0f, Mathf.Min(center.X - halfView.X - LimitLeft, LimitRight - center.X - halfView.X)),
            Mathf.Max(0.0f, Mathf.Min(center.Y - halfView.Y - LimitTop, LimitBottom - center.Y - halfView.Y)));

        if (!TiltFits(halfView, angle, room))
        {
            // Find the largest share of the tilt that fits.
            float fits = 0.0f;
            float fails = 1.0f;
            for (int i = 0; i < 8; i++)
            {
                float mid = (fits + fails) * 0.5f;
                if (TiltFits(halfView, angle * mid, room))
                {
                    fits = mid;
                }
                else
                {
                    fails = mid;
                }
            }

            angle *= fits;
        }

        // The world point at the center of the shaken view is center - shift, where shift is the screen
        // offset turned back by the tilt and converted to world units. Keep the tilted view's bounding box
        // inside the limits by clamping that shift.
        Vector2 halfExtents = GetTiltedHalfExtents(halfView, angle);
        Vector2 shift = offset.Rotated(-angle) / zoom;
        shift.X = ClampShakeShift(shift.X, center.X, LimitLeft + halfExtents.X, LimitRight - halfExtents.X);
        shift.Y = ClampShakeShift(shift.Y, center.Y, LimitTop + halfExtents.Y, LimitBottom - halfExtents.Y);
        offset = (shift * zoom).Rotated(angle);
    }

    private static bool TiltFits(Vector2 halfView, float angle, Vector2 room)
    {
        Vector2 growth = GetTiltedHalfExtents(halfView, angle) - halfView;
        return growth.X <= room.X && growth.Y <= room.Y;
    }

    /// <summary>Half the size of the bounding box of a view tilted by the given angle.</summary>
    private static Vector2 GetTiltedHalfExtents(Vector2 halfView, float angle)
    {
        float cos = Mathf.Abs(Mathf.Cos(angle));
        float sin = Mathf.Abs(Mathf.Sin(angle));
        return new Vector2(
            (halfView.X * cos) + (halfView.Y * sin),
            (halfView.X * sin) + (halfView.Y * cos));
    }

    private static float ClampShakeShift(float shift, float center, float minCenter, float maxCenter)
    {
        // No room on this axis: don't shake along it.
        if (minCenter > maxCenter)
        {
            return 0.0f;
        }

        return Mathf.Clamp(shift, center - maxCenter, center - minCenter);
    }
}
