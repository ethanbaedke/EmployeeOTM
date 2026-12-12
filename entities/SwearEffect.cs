using Godot;
using System;

/// <summary>
/// Cartoon swearing: grawlix words (like "#$%&!") that fly out of a character's head. Plays a burst
/// when started, then one word every so often until Stop is called. Each particle picks a random word
/// from an atlas of outlined words that is built when the effect is created. Call Burst to throw
/// another burst at any time.
/// </summary>
public partial class SwearEffect : Node2D
{
    private static readonly string[] WORDS = { "#$%&!", "@#$%!", "%&*#!", "$#@!", "#@%*!", "&$#%?!" };
    // Angry colours, picked at random per particle. They tint the white text; the black outline stays black.
    private static readonly Color[] COLORS =
    {
        new Color(1.0f, 0.25f, 0.2f),
        new Color(1.0f, 0.6f, 0.1f),
        new Color(1.0f, 0.9f, 0.2f),
        Colors.White,
    };

    // Draw in front of the map outline (z 2).
    private const int Z_INDEX = 3;

    // Atlas of words, one per row.
    private const int FONT_SIZE = 48;
    private const int OUTLINE_SIZE = 14;
    private static readonly Vector2I CELL_SIZE = new Vector2I(240, 80);

    // Particles. Scale is relative to the atlas cell size.
    private const float PARTICLE_LIFETIME = 1.1f;
    private const float PARTICLE_SCALE_MIN = 0.35f;
    private const float PARTICLE_SCALE_MAX = 0.5f;
    private const float PARTICLE_SPREAD_DEGREES = 50.0f;
    private const float PARTICLE_VELOCITY_MIN = 250.0f;
    private const float PARTICLE_VELOCITY_MAX = 420.0f;
    private const float PARTICLE_GRAVITY = 500.0f;
    // Tilt, in degrees, and spin, in degrees per second.
    private const float PARTICLE_ANGLE_RANGE = 25.0f;
    private const float PARTICLE_SPIN_RANGE = 90.0f;

    private const int BURST_AMOUNT = 3;
    // Shortest allowed trickle interval, so a bad value can't flood the screen.
    private const float MIN_TRICKLE_INTERVAL = 0.05f;

    private GpuParticles2D _burst;
    // Single-word emitters, used in turn, so a word never restarts an emitter whose word is still showing.
    private GpuParticles2D[] _trickleEmitters;
    private int _nextTrickleEmitter = 0;
    private Timer _trickleTimer;
    private bool _stopped = false;

    /// <summary>Whether the effect opens with a burst. Set before adding it to the tree.</summary>
    public bool PlayBurstOnStart { get; set; } = true;

    /// <summary>Seconds between idle words after the burst, until stopped. Set before adding it to the tree.</summary>
    public float TrickleInterval { get; set; } = 2.0f;

    public override void _Ready()
    {
        base._Ready();

        ZIndex = Z_INDEX;

        Texture2D atlas = CreateWordAtlas();
        CanvasItemMaterial canvasMaterial = new CanvasItemMaterial();
        // Each row of the atlas is one animation frame; particles pick a random frame and hold it.
        canvasMaterial.ParticlesAnimation = true;
        canvasMaterial.ParticlesAnimHFrames = 1;
        canvasMaterial.ParticlesAnimVFrames = WORDS.Length;
        canvasMaterial.ParticlesAnimLoop = false;
        ParticleProcessMaterial processMaterial = CreateProcessMaterial();

        _burst = CreateEmitter(atlas, canvasMaterial, processMaterial, BURST_AMOUNT);
        _burst.OneShot = true;
        _burst.Explosiveness = 0.9f;

        // A continuous emitter can't go slower than one particle per lifetime, so the trickle is
        // one-shot, single-particle emitters fired on a timer. Restarting an emitter removes its word,
        // so there are enough of them to cover every word that can be showing at once.
        float trickleInterval = Mathf.Max(TrickleInterval, MIN_TRICKLE_INTERVAL);
        int trickleEmitterCount = Mathf.CeilToInt(PARTICLE_LIFETIME / trickleInterval) + 1;
        _trickleEmitters = new GpuParticles2D[trickleEmitterCount];
        for (int i = 0; i < trickleEmitterCount; i++)
        {
            _trickleEmitters[i] = CreateEmitter(atlas, canvasMaterial, processMaterial, 1);
            _trickleEmitters[i].OneShot = true;
        }
        _trickleTimer = new Timer();
        _trickleTimer.WaitTime = trickleInterval;
        _trickleTimer.Timeout += EmitTrickleWord;
        AddChild(_trickleTimer);
        _trickleTimer.Start();

        if (PlayBurstOnStart)
        {
            _burst.Emitting = true;
        }
    }

    private void EmitTrickleWord()
    {
        _trickleEmitters[_nextTrickleEmitter].Restart();
        _nextTrickleEmitter = (_nextTrickleEmitter + 1) % _trickleEmitters.Length;
    }

    /// <summary>Throws a burst of words on top of the trickle. Starting a new burst removes words from the last one still showing.</summary>
    public void Burst()
    {
        if (_stopped)
        {
            return;
        }
        _burst.Restart();
    }

    /// <summary>Stops the trickle, lets the particles already out finish, then frees the effect.</summary>
    public void Stop()
    {
        if (_stopped)
        {
            return;
        }
        _stopped = true;

        _trickleTimer.Stop();
        GetTree().CreateTimer(PARTICLE_LIFETIME).Timeout += () =>
        {
            if (IsInstanceValid(this))
            {
                QueueFree();
            }
        };
    }

    private GpuParticles2D CreateEmitter(Texture2D atlas, CanvasItemMaterial canvasMaterial, ParticleProcessMaterial processMaterial, int amount)
    {
        GpuParticles2D emitter = new GpuParticles2D();
        emitter.Amount = amount;
        emitter.Lifetime = PARTICLE_LIFETIME;
        emitter.Texture = atlas;
        emitter.Material = canvasMaterial;
        emitter.ProcessMaterial = processMaterial;
        // Particles stay where they were thrown rather than following the scientist.
        emitter.LocalCoords = false;
        // Large enough that particles aren't culled while they fly.
        emitter.VisibilityRect = new Rect2(-600.0f, -800.0f, 1200.0f, 1200.0f);
        emitter.Emitting = false;
        AddChild(emitter);
        return emitter;
    }

    private static ParticleProcessMaterial CreateProcessMaterial()
    {
        ParticleProcessMaterial material = new ParticleProcessMaterial();
        material.ParticleFlagDisableZ = true;
        material.Direction = new Vector3(0.0f, -1.0f, 0.0f);
        material.Spread = PARTICLE_SPREAD_DEGREES;
        material.InitialVelocityMin = PARTICLE_VELOCITY_MIN;
        material.InitialVelocityMax = PARTICLE_VELOCITY_MAX;
        material.Gravity = new Vector3(0.0f, PARTICLE_GRAVITY, 0.0f);
        material.AngleMin = -PARTICLE_ANGLE_RANGE;
        material.AngleMax = PARTICLE_ANGLE_RANGE;
        material.AngularVelocityMin = -PARTICLE_SPIN_RANGE;
        material.AngularVelocityMax = PARTICLE_SPIN_RANGE;
        material.ScaleMin = PARTICLE_SCALE_MIN;
        material.ScaleMax = PARTICLE_SCALE_MAX;

        // Pick a random word and hold it.
        material.AnimOffsetMin = 0.0f;
        material.AnimOffsetMax = 1.0f;
        material.AnimSpeedMin = 0.0f;
        material.AnimSpeedMax = 0.0f;

        // Pick a random colour per particle. Constant interpolation keeps the colours distinct.
        Gradient colorGradient = new Gradient();
        colorGradient.InterpolationMode = Gradient.InterpolationModeEnum.Constant;
        float[] offsets = new float[COLORS.Length];
        for (int i = 0; i < COLORS.Length; i++)
        {
            offsets[i] = (float)i / COLORS.Length;
        }
        colorGradient.Offsets = offsets;
        colorGradient.Colors = COLORS;
        material.ColorInitialRamp = new GradientTexture1D { Gradient = colorGradient };

        // Pop in, then shrink away at the end of their life, rather than a soft fade.
        Curve scaleCurve = new Curve();
        scaleCurve.AddPoint(new Vector2(0.0f, 0.4f));
        scaleCurve.AddPoint(new Vector2(0.1f, 1.0f));
        scaleCurve.AddPoint(new Vector2(0.75f, 1.0f));
        scaleCurve.AddPoint(new Vector2(1.0f, 0.0f));
        material.ScaleCurve = new CurveTexture { Curve = scaleCurve };

        return material;
    }

    // Renders every word, white with a black outline, into one column of cells in a viewport.
    private Texture2D CreateWordAtlas()
    {
        SubViewport viewport = new SubViewport();
        viewport.Size = new Vector2I(CELL_SIZE.X, CELL_SIZE.Y * WORDS.Length);
        viewport.TransparentBg = true;
        viewport.Disable3D = true;
        // Keep it rendering, so the texture is never blank on the frame particles first draw it.
        viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Always;
        AddChild(viewport);

        for (int i = 0; i < WORDS.Length; i++)
        {
            Label label = new Label();
            label.Text = WORDS[i];
            label.HorizontalAlignment = HorizontalAlignment.Center;
            label.VerticalAlignment = VerticalAlignment.Center;
            label.AddThemeFontSizeOverride("font_size", FONT_SIZE);
            label.AddThemeColorOverride("font_color", Colors.White);
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", OUTLINE_SIZE);
            label.Position = new Vector2(0.0f, CELL_SIZE.Y * i);
            label.Size = CELL_SIZE;
            viewport.AddChild(label);
        }

        return viewport.GetTexture();
    }
}
