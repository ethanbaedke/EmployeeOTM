using Godot;
using System;

public partial class HolidayPartyArrow : Node2D
{
    [Signal]
    public delegate void ReadyForRemovalEventHandler();

    [Export]
    private Sprite2D _leftArrow;
    [Export]
    private Sprite2D _upArrow;
    [Export]
    private Sprite2D _rightArrow;
    [Export]
    private Sprite2D _downArrow;

    // On a hit, the arrow itself grows and fades out (instead of the regular fade), then is removed.
    // A perfect hit grows bigger than a regular hit. Durations are in seconds.
    private const float PERFECT_HIT_END_SCALE = 1.6f;
    private const float PERFECT_HIT_DURATION = 0.3f;
    private const float HIT_END_SCALE = 1.3f;
    private const float HIT_DURATION = 0.25f;

    // Seconds added to every arrow's target time, to line the arrows up with the music as players hear it.
    // Raise it if hits land early (arrows arrive later and hits are judged later); lower it if they land late.
    private const float TIMING_OFFSET_SECONDS = 0.1f;

    public HolidayPartyArrowData ArrowData = null;
    public float Lifetime = 0.0f;
    public bool HasBeenHit = false;

    // When the arrow reaches the target arrows and should be hit, in seconds of Lifetime, including the timing offset.
    public float TargetTime => ArrowData.TargetTime + TIMING_OFFSET_SECONDS;

    private Color _arrowColor = Colors.White;

    public void InitializeArrow(HolidayPartyArrowData arrowData, Color arrowColor)
    {
        ArrowData = arrowData;
        _arrowColor = arrowColor;
    }

    public void Hit(bool isPerfect)
    {
        if (HasBeenHit)
        {
            OTMLogger.Instance.Warn(this, "Attempted to hit arrow that has already been hit.");
            return;
        }

        HasBeenHit = true;
        if (isPerfect)
        {
            PlayHitAnimation(PERFECT_HIT_END_SCALE, PERFECT_HIT_DURATION);
        }
        else
        {
            PlayHitAnimation(HIT_END_SCALE, HIT_DURATION);
        }
    }

    // Grows the arrow and fades it out, then asks to be removed. Replaces the regular fade (see _Process).
    private void PlayHitAnimation(float endScale, float duration)
    {
        // Start fully visible, since a late hit lands partway through the regular fade.
        Modulate = new Color(Modulate.R, Modulate.G, Modulate.B, 1.0f);

        Tween tween = CreateTween();

        // Scale the arrow sprite rather than this node, since the sprite is offset from this node's origin.
        Sprite2D arrowSprite = GetSpriteForDirection(ArrowData.ArrowDirection);
        if (arrowSprite != null)
        {
            tween.TweenProperty(arrowSprite, "scale", arrowSprite.Scale * endScale, duration)
                .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
            tween.Parallel();
        }
        else
        {
            OTMLogger.Instance.Error(this, $"No arrow sprite for direction {ArrowData.ArrowDirection}. Only fading on hit.");
        }
        tween.TweenProperty(this, "modulate:a", 0.0f, duration)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);

        tween.TweenCallback(Callable.From(() => EmitSignal(SignalName.ReadyForRemoval)));
    }

    private Sprite2D GetSpriteForDirection(Vector2I direction)
    {
        if (direction.X == -1)
        {
            return _leftArrow;
        }
        else if (direction.X == 1)
        {
            return _rightArrow;
        }
        else if (direction.Y == -1)
        {
            return _upArrow;
        }
        else if (direction.Y == 1)
        {
            return _downArrow;
        }
        return null;
    }

    private void SetSpriteColor(Color color)
    {
        _leftArrow.SelfModulate = color;
        _upArrow.SelfModulate = color;
        _rightArrow.SelfModulate = color;
        _downArrow.SelfModulate = color;
    }

    public override void _Ready()
    {
        base._Ready();

        this.Modulate = Colors.Transparent;
    }

    public override void _EnterTree()
    {
        base._EnterTree();

        if (ArrowData == null)
        {
            OTMLogger.Instance.Error(this, "Arrow must be initialized before entering the scene tree.");
            return;
        }

        SetSpriteColor(_arrowColor);

        if (ArrowData.ArrowDirection.X == -1)
        {
            _upArrow.Visible = false;
            _rightArrow.Visible = false;
            _downArrow.Visible = false;
        }
        else if (ArrowData.ArrowDirection.X == 1)
        {
            _leftArrow.Visible = false;
            _upArrow.Visible = false;
            _downArrow.Visible = false;
        }
        else if (ArrowData.ArrowDirection.Y == -1)
        {
            _leftArrow.Visible = false;
            _rightArrow.Visible = false;
            _downArrow.Visible = false;
        }
        else if (ArrowData.ArrowDirection.Y == 1)
        {
            _leftArrow.Visible = false;
            _upArrow.Visible = false;
            _rightArrow.Visible = false;
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (ArrowData == null)
        {
            return;
        }

        float beatTime = OtmAudioManager.Instance.GetBeatTime();

        Lifetime += (float)delta;
        float _timeRemaining = TargetTime - Lifetime;

        // A hit arrow runs its own grow-and-fade animation and removes itself when it ends.
        // It keeps sliding onto the target arrows, so an early hit still lands in place.
        if (HasBeenHit)
        {
            float hitOffset = _timeRemaining > 0.0f ? Mathf.Lerp(0.0f, -345.0f, _timeRemaining / (beatTime * 2.0f)) : 0.0f;
            this.Position = new Vector2(this.Position.X, hitOffset);
            return;
        }

        if (_timeRemaining <= -beatTime)
        {
            EmitSignal("ReadyForRemoval");
        }
        // Stay alive 1 beat after hitting the users arrows.
        else if (_timeRemaining <= 0.0f)
        {
            this.Position = new Vector2(this.Position.X, 0.0f);
            float modulation = Mathf.Lerp(0.0f, 1.0f, (_timeRemaining + beatTime) / beatTime);
            this.Modulate = new Color(this.Modulate.R, this.Modulate.G, this.Modulate.B, modulation);
        }
        else if (_timeRemaining <= beatTime * 2.0f)
        {
            float modulation = Mathf.Lerp(1.0f, 0.0f, (_timeRemaining - beatTime) / beatTime);
            this.Modulate = new Color(this.Modulate.R, this.Modulate.G, this.Modulate.B, modulation);
            float offset = Mathf.Lerp(0.0f, -345.0f, _timeRemaining / (beatTime * 2.0f));
            this.Position = new Vector2(this.Position.X, offset);
        }
        else
        {
            this.Modulate = Colors.Transparent;
        }
    }
}
