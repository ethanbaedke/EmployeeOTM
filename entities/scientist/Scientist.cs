using Godot;
using Godot.Collections;
using System;

public partial class Scientist : CharacterBody2D
{

    [Signal]
    public delegate void ScientistCollidedEventHandler(Scientist otherScientist);

    [Export]
	public Sprite2D Sprite;
    [Export]
    private AnimationPlayer _animPlayer;
    [Export]
    private CollisionShape2D _collisionShape;
    // Dust left behind while running. Uses a copy of _burstDust's particle material, aimed behind the scientist.
    [Export]
    private GpuParticles2D _runDust;
    // Extra dust kicked up all at once on landing.
    [Export]
    private GpuParticles2D _burstDust;
    // Fading, coloured copies of the scientist left behind while moving fast. Only shown during mini-games, building up
    // along with the screen effects.
    [Export]
    private GpuParticles2D _afterimages;
    // Shows the player's name above the scientist. Hidden for scientists without a name.
    [Export]
    private Label _nameLabel;
    // Moves the name from its usual spot, for scientists placed where it wouldn't be seen (such as at the top of the screen).
    [Export]
    private Vector2 _nameOffset = Vector2.Zero;

    // Minimum downward speed when touching the ground for the landing dust to play, so stepping off small ledges stays quiet.
    private const float LAND_DUST_MIN_FALL_SPEED = 400.0f;
    // Minimum horizontal speed on the ground for running dust to emit, so slow shuffles and turnarounds stay quiet.
    private const float RUN_DUST_MIN_SPEED = 300.0f;
    // How much running dust rises as it kicks out behind the scientist (0 is flat along the ground, 1 is 45 degrees up).
    private const float RUN_DUST_RISE = 1.0f;
    // Spread of running dust around its kick direction, in degrees.
    private const float RUN_DUST_SPREAD = 15.0f;
    // Gravity on running dust. Lighter than the burst dust's, so the small kick behind the scientist arcs visibly upward before landing.
    private const float RUN_DUST_GRAVITY = 400.0f;

    // Minimum speed in any direction for afterimages to appear, so they don't pile up behind a scientist who is standing around.
    private const float AFTERIMAGE_MIN_SPEED = 300.0f;

    // How many burst emitters take turns, so a new burst doesn't clear one that's still showing.
    // Restarting an emitter removes all its particles, so this must cover every burst that can happen within one burst lifetime.
    private const int BURST_DUST_EMITTER_COUNT = 4;

    // Match the highlight of MenuOptionLabel, but larger since scientists are small.
    private static readonly Color HIGHLIGHT_COLOR = new Color(1.0f, 0.82f, 0.25f);
    private const float HIGHLIGHT_SCALE = 1.4f;
    private const float HIGHLIGHT_TWEEN_DURATION = 0.12f;
    // In texture pixels.
    private const float SINGLED_OUT_OUTLINE_WIDTH = 60.0f;
    // Only the sprite grows, not the collision shape, so they still fit everywhere they did before.
    // Kept small enough that the sprite still fits under platforms, which have 136 pixels below them.
    private const float SINGLED_OUT_SPRITE_SCALE = 1.2f;

    private ParticleProcessMaterial _runDustMaterial;
    // Where the dust emitters sit relative to the scientist, taken from the scene.
    private Vector2 _dustOffset;
    // _burstDust plus copies of it, used in turn.
    private GpuParticles2D[] _burstDustEmitters;
    private int _nextBurstDustEmitter = 0;
    // The name's font size from the scene, before any shrinking.
    private int? _nameLabelFontSize = null;
    private Tween _highlightTween = null;
    // The sprite's size and place, and the name's offsets, from before any singling out.
    private Vector2? _baseSpriteScale = null;
    private Vector2 _baseSpritePosition;
    private float _baseNameOffsetTop;
    private float _baseNameOffsetBottom;

	public const double MAX_GROUND_SPEED = 750.0f;
	// Stunned scientists run at most this fast, compared to normal.
	private const float STUNNED_SPEED_FACTOR = 0.85f;
	// How quickly speed builds toward the maximum, both on the ground and in the air.
	public const double MAX_GROUND_ACCELERATION = 6000.0f;
	public const double MAX_GROUND_DECELERATION = 20000.0f;
	const double MAX_GROUND_TURN_ACCELERATION = 50000.0f;
	// How quickly scientists stop and turn in the air.
	public const double MAX_AIR_ACCELERATION = 8000.0f;
	public const double MAX_FALL_SPEED = 1500.0f;
	public const double GRAVITY = 5000.0f;
	const double KNOCKBACK_DURATION = 0.3f;
	// Everyone in a collision is knocked back at least this fast, however slowly they ran into each other.
	private const float MIN_KNOCKBACK_SPEED = 800.0f;
	private const float MIN_KNOCKBACK_RISE_SPEED = 400.0f;
	// How fast a scientist is knocked back compared to how fast the other one ran into them.
	private const float KNOCKBACK_SPEED_FACTOR = 1.5f;
	private const float KNOCKBACK_RISE_FACTOR = 0.5f;
	// Seconds before the same two scientists can knock each other back again, so one collision only counts once.
	private const float KNOCKBACK_COOLDOWN = 0.1f;

	public const double JUMP_FORCE = 1200.0f;
	public const double JUMP_HOLD_FORCE = 2000.0f;
	// Letting go of jump slows the rise to this speed, so the sooner it's let go, the lower the jump.
	private const float JUMP_RELEASE_SPEED = 300.0f;
	// Letting go sooner than this many seconds into a jump makes no difference, so even the quickest tap is a real hop.
	private const float MIN_JUMP_TIME = 0.05f;
	// Seconds after leaving the ground that scientists can still jump.
	private const float COYOTE_TIME = 0.1f;
	// Seconds before landing that a jump can be pressed, to happen on landing.
	private const float JUMP_BUFFER_TIME = 0.1f;


	// Seconds the side profile stays after input stops, so it doesn't flash to the front between pressing left and right.
	private const float FACE_FRONT_DELAY = 0.08f;

	public EmployeeData HeldEmployeeData = null;

	private PackedScene _playerControllerScene = GD.Load<PackedScene>("res://entities/scientist/PlayerController.tscn");
	private PackedScene _aiControllerScene = GD.Load<PackedScene>("res://entities/scientist/AIController.tscn");

	private float _movement_direction = 0.0f;
	// Who this scientist last knocked back or was knocked back by, and how long until that can happen again.
	private Scientist _knockbackPartner = null;
	private float _knockbackCooldown = 0.0f;
	// The velocity going into the last move. Running into something stops a scientist, so this is how fast it was hit.
	private Vector2 _impactVelocity = Vector2.Zero;
	private Vector2 _knockback_velocity = Vector2.Zero;
	private float _knockback_timer = 0.0f;
    private bool _ignoreInput = false;
    private bool _movementLocked = false;
    private bool _readyToUnstun = false;
    // From being stunned until fully recovered.
    private bool _isStunned = false;

	// Time left to jump after leaving the ground. Full while on the ground.
	private float _coyoteTimer = 0.0f;
	// Time left for a jump pressed in the air to happen on landing.
	private float _jumpBufferTimer = 0.0f;
	// Whether the scientist is rising from a jump that hasn't been cut short.
	private bool _jumpRising = false;
	private bool _jumpReleased = false;
	private float _jumpTime = 0.0f;

	private CompressedTexture2D _frontTexture = null;
	// Faces right. Null if the skin has none, which leaves the scientist facing the front.
	private CompressedTexture2D _sideTexture = null;
	// -1 for left, 1 for right, 0 for the front.
	private int _facing = 0;
	private float _faceFrontTimer = 0.0f;

	// With showName off, no name shows above the scientist, such as during mini-games.
	public void InitializeScientist(EmployeeData employeeData, Dictionary<MatchData.MatchModifier, int> matchModifiers, bool showName = true)
	{
		HeldEmployeeData = employeeData;

        // Set texture and color.
        ApplyAppearance(HeldEmployeeData.EmployeeTexture, HeldEmployeeData.EmpColor);

        // Set name. Tournament AI show theirs too, so players always know who everyone is.
        // Nobody has a name in a single game, so nothing shows there.
        bool named = HeldEmployeeData.PlayerName.Length > 0 || HeldEmployeeData.AIName.Length > 0;
        ShowName(showName && named ? HeldEmployeeData.DisplayName : "");

		// Create controller.
		if (employeeData.inputDevice == -2)
		{
			AIController controller = _aiControllerScene.Instantiate<AIController>();
			this.AddChild(controller);
		}
		else
		{
			PlayerController controller = _playerControllerScene.Instantiate<PlayerController>();
			controller.InputDevice = employeeData.inputDevice;
			this.AddChild(controller);
		}
	}

    /// <summary>
    /// Sets the scientist's skin and colors without touching its employee data. Used directly by scientists
    /// that have no employee data, such as those in tutorial scenes.
    /// </summary>
    public void ApplyAppearance(CompressedTexture2D texture, EmployeeColor employeeColor)
    {
        _appearanceColor = employeeColor;
        SetTexture(texture);
        ShaderMaterial shaderMat = Sprite.Material as ShaderMaterial;
        shaderMat.SetShaderParameter("primary", employeeColor.PrimaryColor);
        shaderMat.SetShaderParameter("secondary", employeeColor.SecondaryColor);
        shaderMat.SetShaderParameter("tertiary", employeeColor.TertiaryColor);
        UpdateNameColor();
    }

    /// <summary>
    /// The primary color the scientist is drawn in. Unlike HeldEmployeeData, also set for scientists without
    /// employee data, such as those in tutorial scenes.
    /// </summary>
    public Color PrimaryColor => _appearanceColor?.PrimaryColor ?? Colors.White;
    private EmployeeColor _appearanceColor = null;
    // Whether the name is in HIGHLIGHT_COLOR, to show the scientist is selected in a menu.
    private bool _nameHighlighted = false;

    // The name is in the scientist's primary color, outlined in its darkest one, like on the star sheet.
    // A highlighted name is in HIGHLIGHT_COLOR instead, with the same outline.
    private void UpdateNameColor()
    {
        _nameLabel.AddThemeColorOverride("font_color", _nameHighlighted ? HIGHLIGHT_COLOR : PrimaryColor);
        _nameLabel.AddThemeColorOverride("font_outline_color", _appearanceColor?.DarkestColor ?? Colors.Black);
    }

    /// <summary>Stops the scientist's own sound effects (jumping and collisions), such as for tutorial scenes.</summary>
    public bool SoundEffectsMuted { get; set; } = false;
    /// <summary>Whether the scientist triggers full-screen effects (the stun shockwave). Off for tutorial scenes, which are drawn in their own small viewport.</summary>
    public bool ScreenEffectsEnabled { get; set; } = true;

    // The space the name takes up above the scientist, or zero if there's no name there.
    public float NameHeight => _nameLabel.Visible && _nameOffset == Vector2.Zero ? _nameLabel.Size.Y : 0.0f;

    /// <summary>Changes the normal size of the name. Undoes any shrinking from SetNameMaxWidth, so call this first.</summary>
    public void SetNameFontSize(int fontSize)
    {
        _nameLabelFontSize = fontSize;
        _nameLabel.AddThemeFontSizeOverride("font_size", fontSize);
    }

    // Shrinks the name if it's wider than this, so it doesn't run into a neighbor's.
    public void SetNameMaxWidth(float maxWidth)
    {
        // Measure at the normal size, not one left over from an earlier call.
        _nameLabelFontSize ??= _nameLabel.GetThemeFontSize("font_size");
        int fontSize = _nameLabelFontSize.Value;
        float width = _nameLabel.GetThemeFont("font").GetStringSize(_nameLabel.Text, fontSize: fontSize).X;
        if (width > maxWidth)
        {
            fontSize = Mathf.Max(1, Mathf.FloorToInt(fontSize * maxWidth / width));
        }
        _nameLabel.AddThemeFontSizeOverride("font_size", fontSize);
    }

    /// <summary>How fast this scientist can run compared to normal, such as for one with a special role. Being stunned slows them on top of this.</summary>
    public float SpeedFactor { get; set; } = 1.0f;
    private float MaxRunSpeed => (float)MAX_GROUND_SPEED * SpeedFactor * (_isStunned ? STUNNED_SPEED_FACTOR : 1.0f);

    /// <summary>Whether bumping into another scientist can stun this one.</summary>
    public bool CanBeStunned { get; set; } = true;
    /// <summary>Whether bumping into another scientist can stun them.</summary>
    public bool CanStunOthers { get; set; } = true;
    /// <summary>Scientists on the same team don't stun each other when they bump. Null to be stunned by everyone.</summary>
    public int? StunTeam { get; set; } = null;

    public async void Stun()
    {
        if (_animPlayer.IsPlaying() || _readyToUnstun)
        {
            return;
        }

        _isStunned = true;
        _animPlayer.Play("stun");
        SetCollisionLayerValue(5, false);
        SetCollisionMaskValue(5, false);
        SetCollisionLayerValue(6, true);
        if (SoundEffectsMuted == false)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Collision);
        }
        if (ScreenEffectsEnabled)
        {
            LiquidWarp.Instance.AddShockwave(this);
        }
        await ToSignal(_animPlayer, AnimationPlayer.SignalName.AnimationFinished);
        _readyToUnstun = true;
    }

    public void Unstun()
    {
        if (_readyToUnstun == false)
        {
            return;
        }

        _readyToUnstun = false;
        _isStunned = false;
        SetCollisionLayerValue(5, true);
        SetCollisionMaskValue(5, true);
        SetCollisionLayerValue(6, false);
        _animPlayer.Play("unstun");
    }

    /// <summary>
    /// Stops the scientist where it is, for when it's eliminated but still shown (for example while it
    /// sinks). It stops processing and moving, and stops colliding so nothing can stand on it or hit it.
    /// Dust and afterimages already out play out rather than freezing in the air.
    /// </summary>
    public void Freeze()
    {
        _runDust.Emitting = false;
        _afterimages.Emitting = false;
        // Particle emitters otherwise inherit the disabled process mode below, which freezes their particles.
        _runDust.ProcessMode = ProcessModeEnum.Pausable;
        _afterimages.ProcessMode = ProcessModeEnum.Pausable;
        foreach (GpuParticles2D emitter in _burstDustEmitters)
        {
            emitter.ProcessMode = ProcessModeEnum.Pausable;
        }

        ProcessMode = ProcessModeEnum.Disabled;
        Velocity = Vector2.Zero;
        // Deferred, since this may be called from a physics callback.
        SetDeferred(CollisionObject2D.PropertyName.CollisionLayer, 0);
        SetDeferred(CollisionObject2D.PropertyName.CollisionMask, 0);
    }

    public void SetIgnoreInput(bool value)
    {
        _ignoreInput = value;
        if (value)
        {
            // Controllers may not send another direction while a stick is held still.
            _movement_direction = 0.0f;
            _jumpBufferTimer = 0.0f;
        }
    }

    public void SetMovementLocked(bool value)
    {
        _movementLocked = value;
    }

    /// <summary>Where the scientist's body is from left to right: its left edge (X) and right edge (Y).</summary>
    public Vector2 GetGlobalBodySpan()
    {
        Rect2 body = _collisionShape.GlobalTransform * _collisionShape.Shape.GetRect();
        return new Vector2(body.Position.X, body.End.X);
    }

    public void UpdateColor(EmployeeColor employeeColor)
    {
        HeldEmployeeData.EmpColor = employeeColor;
        _appearanceColor = employeeColor;
		ShaderMaterial shaderMat = Sprite.Material as ShaderMaterial;
		shaderMat.SetShaderParameter("primary", employeeColor.PrimaryColor);
        shaderMat.SetShaderParameter("secondary", employeeColor.SecondaryColor);
        shaderMat.SetShaderParameter("tertiary", employeeColor.TertiaryColor);
        UpdateNameColor();
    }

    public void UpdateSprite(CompressedTexture2D texture)
    {
        HeldEmployeeData.EmployeeTexture = texture;

        SetTexture(texture);
    }

    // Expects the front texture of a skin.
    private void SetTexture(CompressedTexture2D frontTexture)
    {
        _frontTexture = frontTexture;
        _sideTexture = GameManager.GetSideTexture(frontTexture);
        ShowFacing();
    }

    // Faces the direction being pressed, whichever way the scientist is really moving.
    private void UpdateFacing(double delta)
    {
        int facing = Mathf.Sign(_movement_direction);
        if (facing != 0)
        {
            _faceFrontTimer = FACE_FRONT_DELAY;
        }
        else if (_faceFrontTimer > 0.0f)
        {
            _faceFrontTimer -= (float)delta;
            return;
        }

        if (facing != _facing)
        {
            _facing = facing;
            ShowFacing();
        }
    }

    private void ShowFacing()
    {
        bool showSide = _facing != 0 && _sideTexture != null;
        CompressedTexture2D texture = showSide ? _sideTexture : _frontTexture;
        float mirror = showSide && _facing < 0 ? -1.0f : 1.0f;

        Sprite.Texture = texture;
        // Mirrored with the scale, since the sprite's outline doesn't work with FlipH.
        Sprite.Scale = new Vector2(Mathf.Abs(Sprite.Scale.X) * mirror, Sprite.Scale.Y);
        _afterimages.Texture = texture;
        ((ShaderMaterial)_afterimages.Material).SetShaderParameter("mirror", mirror);
    }

    public void UpdateName(string playerName)
    {
        HeldEmployeeData.PlayerName = playerName;
        ShowName(playerName);
    }

    // Changes only the name shown above the head, not the employee's data. Hidden when empty.
    private void ShowName(string name)
    {
        _nameLabel.Text = name;
        _nameLabel.Visible = name.Length > 0;
    }

    /// <summary>
    /// Grows the scientist and colors its name, to show it's selected in a menu. Only for frozen scientists,
    /// since this scales the physics body.
    /// </summary>
    public void SetHighlighted(bool highlighted, float highlightScale = HIGHLIGHT_SCALE)
    {
        _nameHighlighted = highlighted;
        UpdateNameColor();
        // Draw over neighbors while enlarged.
        ZIndex = highlighted ? 1 : 0;

        _highlightTween?.Kill();
        // Not bound to this scientist, since a frozen node's own tweens don't run.
        _highlightTween = GetTree().CreateTween().SetIgnoreTimeScale(true);
        _highlightTween.TweenProperty(this, "scale", Vector2.One * (highlighted ? highlightScale : 1.0f), HIGHLIGHT_TWEEN_DURATION)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
    }

    /// <summary>
    /// Outlines the scientist in the highlight color and draws them larger, to single them out
    /// during a mini game. Unlike SetHighlighted, this works while they're moving.
    /// </summary>
    public void SetSingledOut(bool singledOut)
    {
        ShaderMaterial shaderMat = Sprite.Material as ShaderMaterial;
        shaderMat.SetShaderParameter("outline_color", HIGHLIGHT_COLOR);
        shaderMat.SetShaderParameter("outline_width", singledOut ? SINGLED_OUT_OUTLINE_WIDTH : 0.0f);

        if (_baseSpriteScale == null)
        {
            _baseSpriteScale = Sprite.Scale.Abs();
            _baseSpritePosition = Sprite.Position;
            _baseNameOffsetTop = _nameLabel.OffsetTop;
            _baseNameOffsetBottom = _nameLabel.OffsetBottom;
        }

        // Grow the sprite from its feet, and lift everything above its head by as much as it grew.
        Vector2 baseScale = _baseSpriteScale.Value;
        float scale = singledOut ? SINGLED_OUT_SPRITE_SCALE : 1.0f;
        float baseHeight = Sprite.Texture.GetHeight() * baseScale.Y;
        float growth = baseHeight * (scale - 1.0f);
        Sprite.Scale = baseScale * scale;
        ShowFacing();
        Sprite.Position = _baseSpritePosition - new Vector2(0.0f, growth / 2.0f);
        _afterimages.Position = Sprite.Position;
        ((ShaderMaterial)_afterimages.Material).SetShaderParameter("size", scale);
        _nameLabel.OffsetTop = _baseNameOffsetTop - growth;
        _nameLabel.OffsetBottom = _baseNameOffsetBottom - growth;
        GetNodeOrNull<Node2D>("StunEffect")?.Set(Node2D.PropertyName.Position, new Vector2(0.0f, -growth));
    }

	public float MovementDirection => _movement_direction;

	// Expects a direciton between (-1.0, 1.0).
	public void SetMovementDirection(float dir)
	{
        if (_ignoreInput)
        {
            _movement_direction = 0.0f;
            return;
        }

		_movement_direction = dir;
	}

	/// <summary>
	/// Call with isInitialJump when jump is pressed, then without it for as long as jump is held.
	/// A jump pressed just after leaving the ground still happens, and one pressed just before landing happens on landing.
	/// </summary>
	public void Jump(bool isInitialJump, double delta)
	{
        if (_ignoreInput || ProcessMode == ProcessModeEnum.Disabled)
        {
            return;
        }

		if (isInitialJump)
		{
			_jumpReleased = false;
			if (_coyoteTimer > 0.0f)
			{
				StartJump();
			}
			else
			{
				_jumpBufferTimer = JUMP_BUFFER_TIME;
			}
		}
		else if (this.Velocity.Y < 0) 
		{ 
			this.Velocity = new Vector2(this.Velocity.X, this.Velocity.Y - (float)JUMP_HOLD_FORCE * (float)delta); //the user is holding jump, slowly decrease their vertical velocity until they hit the peak of their jump
		}
	}

	/// <summary>Call when jump is let go, to cut the jump short.</summary>
	public void ReleaseJump()
	{
		_jumpReleased = true;
	}

	private void StartJump()
	{
		Velocity = new Vector2(Velocity.X, -(float)JUMP_FORCE);
		_coyoteTimer = 0.0f;
		_jumpBufferTimer = 0.0f;
		_jumpRising = true;
		_jumpTime = 0.0f;
		if (SoundEffectsMuted == false)
		{
			OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Jump);
		}
	}

	// Slows the rise once jump has been let go.
	private void UpdateJumpRelease(double delta)
	{
		if (_jumpRising == false)
		{
			return;
		}

		_jumpTime += (float)delta;
		if (Velocity.Y >= 0.0f)
		{
			_jumpRising = false;
		}
		else if (_jumpReleased && _jumpTime >= MIN_JUMP_TIME)
		{
			Velocity = new Vector2(Velocity.X, Mathf.Max(Velocity.Y, -JUMP_RELEASE_SPEED));
			_jumpRising = false;
		}
	}

	// Call after moving. Does a jump that was pressed just before landing.
	private void UpdateJumpTimers(double delta)
	{
		if (IsOnFloor())
		{
			_coyoteTimer = COYOTE_TIME;
			if (_jumpBufferTimer > 0.0f)
			{
				StartJump();
			}
		}
		else
		{
			_coyoteTimer -= (float)delta;
		}
		_jumpBufferTimer -= (float)delta;
	}
	public ScientistController TryGetController()
	{
		ScientistController controller = null;
		foreach (Node node in GetChildren())
		{
			if (node is ScientistController sc)
			{
				controller = sc;
			}
		}
		return controller;
	}

	private void EmitDustBurst()
	{
		GpuParticles2D emitter = _burstDustEmitters[_nextBurstDustEmitter];
		_nextBurstDustEmitter = (_nextBurstDustEmitter + 1) % _burstDustEmitters.Length;

		emitter.GlobalPosition = GlobalPosition + _dustOffset;
		emitter.Restart();
	}

	public override void _Ready()
	{
		base._Ready();

		// Scientists without employee data may not have been given a skin.
		if (_frontTexture == null)
		{
			SetTexture((CompressedTexture2D)Sprite.Texture);
		}

		// Move the offsets rather than the position, which would stop the label from resizing to fit its text.
		_nameLabel.OffsetLeft += _nameOffset.X;
		_nameLabel.OffsetRight += _nameOffset.X;
		_nameLabel.OffsetTop += _nameOffset.Y;
		_nameLabel.OffsetBottom += _nameOffset.Y;

		// Running dust looks the same as the burst dust, but kicks out behind instead of straight up.
		_runDustMaterial = (ParticleProcessMaterial)_burstDust.ProcessMaterial.Duplicate();
		_runDustMaterial.Spread = RUN_DUST_SPREAD;
		_runDustMaterial.Gravity = new Vector3(0.0f, RUN_DUST_GRAVITY, 0.0f);
		_runDust.ProcessMaterial = _runDustMaterial;

		// The dust emitters don't follow the scientist on their own. They're moved to its feet only when they emit,
		// so dust already out stays where it landed instead of being dragged along when the scientist jumps.
		_dustOffset = _runDust.Position;
		_runDust.TopLevel = true;
		_burstDust.TopLevel = true;

		// Copies of the burst emitter, so landings in quick succession don't cut each other's dust off.
		_burstDustEmitters = new GpuParticles2D[BURST_DUST_EMITTER_COUNT];
		_burstDustEmitters[0] = _burstDust;
		for (int i = 1; i < BURST_DUST_EMITTER_COUNT; i++)
		{
			GpuParticles2D copy = (GpuParticles2D)_burstDust.Duplicate();
			copy.Name = $"{_burstDust.Name}{i + 1}";
			AddChild(copy);
			_burstDustEmitters[i] = copy;
		}
	}

    public override void _Process(double delta)
    {
        base._Process(delta);

        // Ensure we aren't overlapping with any other employees before unstunning.
        if (_readyToUnstun)
        {
            PhysicsShapeQueryParameters2D query = new PhysicsShapeQueryParameters2D
            {
                Shape = _collisionShape.Shape,
                Transform = _collisionShape.GlobalTransform,
                CollideWithAreas = false,
                CollideWithBodies = true,
            };
            Array<Dictionary> hits = GetWorld2D().DirectSpaceState.IntersectShape(query);
            int playerHitCount = 0;
            foreach (Dictionary hitDict in hits)
            {
                if (hitDict["collider"].As<PhysicsBody2D>() is Scientist)
                {
                    playerHitCount++;
                }
            }

            // Unstun. Checking against 1 because shape cast will always hit self.
            if (playerHitCount == 1)
            {
                Unstun();
            }
        }
    }

	public override void _PhysicsProcess(double delta)
	{
        UpdateFacing(delta);

        if (_movementLocked)
        {
            Velocity = Vector2.Zero;
            _impactVelocity = Vector2.Zero;
            _runDust.Emitting = false;
            _afterimages.Emitting = false;
            MoveAndSlide();
            _jumpBufferTimer = 0.0f;
            UpdateJumpTimers(delta);
            return;
        }

		// Apply gravity.
		ApplyGravity(delta);
		UpdateJumpRelease(delta);

		// Apply movement direction.
		ApplyHorizontalMovement(delta);


		if (_knockbackCooldown > 0)
			_knockbackCooldown -= (float)delta;

		if (_knockback_timer > 0)
		{
			_knockback_timer -= (float)delta;

			Velocity = new Vector2(
				_knockback_velocity.X,
				Velocity.Y
			);

			_knockback_velocity = _knockback_velocity.MoveToward(
				Vector2.Zero,
				3000.0f * (float)delta
			);
		}

		bool wasOnFloor = IsOnFloor();
		float fallSpeed = Velocity.Y;
		_impactVelocity = Velocity;
		MoveAndSlide();

		if (wasOnFloor == false && IsOnFloor() && fallSpeed >= LAND_DUST_MIN_FALL_SPEED)
		{
			EmitDustBurst();
		}

		_runDust.Emitting = IsOnFloor() && Mathf.Abs(Velocity.X) >= RUN_DUST_MIN_SPEED;
		if (_runDust.Emitting)
		{
			_runDust.GlobalPosition = GlobalPosition + _dustOffset;
			_runDustMaterial.Direction = new Vector3(-Mathf.Sign(Velocity.X), -RUN_DUST_RISE, 0.0f);
		}

		// Progress is 0 outside mini-games, including for the attract screen's footage.
		float afterimageStrength = OtmScreenEffects.Instance.MiniGameProgress;
		_afterimages.Emitting = afterimageStrength > 0.0f && Velocity.Length() >= AFTERIMAGE_MIN_SPEED;
		((ShaderMaterial)_afterimages.Material).SetShaderParameter("strength", afterimageStrength);

		// Before collisions, so being knocked back isn't replaced by a jump.
		UpdateJumpTimers(delta);

		//check for collisions between scientists
		CollisionDetection();
	}

	private void ApplyGravity(double delta)
	{
		this.Velocity = Velocity.MoveToward(new Vector2(Velocity.X, (float)MAX_FALL_SPEED), (float)GRAVITY * (float)delta);
	}

	private void ApplyHorizontalMovement(double delta)
	{
		Velocity = new Vector2(StepHorizontalVelocity(IsOnFloor(), _movement_direction, Velocity.X, (float)delta, MaxRunSpeed), Velocity.Y);
	}

	// The horizontal velocity after moving in the given direction for a moment. Public for NavGraph's jump trace.
	public static float StepHorizontalVelocity(bool onFloor, float direction, float velocityX, float delta, float maxSpeed = (float)MAX_GROUND_SPEED)
	{
		float targetSpeed = maxSpeed * direction;
		bool stopping = Mathf.IsZeroApprox(direction);
		bool turning = velocityX * direction < 0.0f;

		if (onFloor && stopping)
		{
			// Stop quickly when no direction is pressed.
			return Mathf.MoveToward(velocityX, 0.0f, (float)MAX_GROUND_DECELERATION * delta);
		}
		if (onFloor && turning)
		{
			// Turn quickly when pressing the opposite direction. Only down to a stop, so turning isn't a faster way to build speed.
			return Mathf.MoveToward(velocityX, 0.0f, (float)MAX_GROUND_TURN_ACCELERATION * delta);
		}
		if (onFloor == false && (stopping || turning || Mathf.Abs(velocityX) > Mathf.Abs(targetSpeed)))
		{
			return Mathf.MoveToward(velocityX, targetSpeed, (float)MAX_AIR_ACCELERATION * delta);
		}
		return Mathf.MoveToward(velocityX, targetSpeed, (float)MAX_GROUND_ACCELERATION * delta);
	}
	private void CollisionDetection()
	{
		for (int i = 0; i < GetSlideCollisionCount(); i++)
		{
			KinematicCollision2D collision = GetSlideCollision(i);

			if (collision.GetCollider() is Scientist otherScientist)
			{
				Vector2 normal = collision.GetNormal();

				if (Mathf.Abs(normal.X) > Mathf.Abs(normal.Y))
				{
                    // Each is stunned only if they can be, and the other can stun. Teammates never stun each other.
                    bool teammates = StunTeam != null && StunTeam == otherScientist.StunTeam;
                    if (teammates == false && CanBeStunned && otherScientist.CanStunOthers)
                    {
                        this.Stun();
                    }
                    if (teammates == false && otherScientist.CanBeStunned && CanStunOthers)
                    {
                        otherScientist.Stun();
                    }
                    EmitSignal(SignalName.ScientistCollided, otherScientist);
					CalculateCollision(otherScientist, normal.X);
				}
			}
		}
	}

	// Knocks both scientists away from each other. The faster one ran into the other, the harder the other is launched.
	private void CalculateCollision(Scientist otherScientist, float normalX)
	{
		// One collision can be reported several times, and by both scientists.
		if ((_knockbackCooldown > 0.0f && _knockbackPartner == otherScientist)
			|| (otherScientist._knockbackCooldown > 0.0f && otherScientist._knockbackPartner == this))
		{
			return;
		}

		// The normal points from the other scientist to this one.
		float away = Mathf.Sign(normalX);
		float speed = Mathf.Max(0.0f, -_impactVelocity.X * away);
		float otherSpeed = Mathf.Max(0.0f, otherScientist._impactVelocity.X * away);
		ApplyCollisionKnockback(away, otherSpeed);
		otherScientist.ApplyCollisionKnockback(-away, speed);

		_knockbackPartner = otherScientist;
		_knockbackCooldown = KNOCKBACK_COOLDOWN;
		otherScientist._knockbackPartner = this;
		otherScientist._knockbackCooldown = KNOCKBACK_COOLDOWN;
	}

	private void ApplyCollisionKnockback(float direction, float hitSpeed)
	{
		// Scientists who are already flying from a knockback don't launch others even harder.
		float launchSpeed = Mathf.Min(hitSpeed, (float)MAX_GROUND_SPEED) * KNOCKBACK_SPEED_FACTOR;
		KnockBack(
			direction * Mathf.Max(launchSpeed, MIN_KNOCKBACK_SPEED),
			-Mathf.Max(launchSpeed * KNOCKBACK_RISE_FACTOR, MIN_KNOCKBACK_RISE_SPEED));
	}
	/// <summary>
	/// Knocks the scientist away like a collision does: pushed sideways at speedX, slowing over KNOCKBACK_DURATION,
	/// and its vertical velocity set to velocityY.
	/// </summary>
	public void KnockBack(float speedX, float velocityY)
	{
		// Otherwise it would be held back and only happen once the scientist is unlocked.
		if (_movementLocked)
		{
			return;
		}

		// Scientists can't jump out of a knockback, and letting go of jump doesn't weaken it.
		_coyoteTimer = 0.0f;
		_jumpRising = false;
		_knockback_velocity = new Vector2(speedX, 0.0f);
		Velocity = new Vector2(Velocity.X, velocityY);
		_knockback_timer = (float)KNOCKBACK_DURATION;
	}
}
