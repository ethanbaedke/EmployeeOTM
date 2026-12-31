using Godot;
using System;

public partial class CoffeePot : Area2D
{
    [Export]
    private Sprite2D _coffeeSprite;
    [Export]
    private CollisionShape2D _collisionShape;
    // Rises from the pot while its coffee is ready to pick up.
    [Export]
    private CpuParticles2D _steam;
    // Warm glow around the pot. Brightens from 0 to 1 as the coffee fills.
    [Export]
    private PointLight2D _warmLight;

    private const float COFFEE_FILL_RATE = 0.25f;

    private PackedScene _coffeeCupScene = GD.Load<PackedScene>("res://entities/coffee_cup.tscn");
    private float _fillPercentage = 0.0f;
    private bool _coffeeReady = false;
    private bool _brewEnabled = false;

    public void SetBrewEnabled(bool enabled)
    {
        _brewEnabled = enabled;
    }

    /// <summary>
    /// Fills the pot right away, with its steam already rising, as if it had been brewing for a while.
    /// Call after the pot is ready.
    /// </summary>
    public void FillInstantly()
    {
        _fillPercentage = 1.0f;
        SetCoffeeFillPercentage(_fillPercentage);
        // Start with steam already in the air instead of just beginning to rise.
        _steam.Preprocess = _steam.Lifetime;
        SetCoffeeReady();
    }

    private void GiveCoffeeToScientist(Scientist scientist)
    {
        _coffeeReady = false;
        _steam.Emitting = false;
        _fillPercentage = 0.0f;
        SetCoffeeFillPercentage(_fillPercentage);
        HeldItem coffeeCup = _coffeeCupScene.Instantiate<HeldItem>();
        scientist.AddChild(coffeeCup);
        // Scientists in the tutorial are muted.
        if (scientist.SoundEffectsMuted == false)
        {
            OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CoffeePour);
        }
    }

    private void SetCoffeeReady()
    {
        _coffeeReady = true;
        _steam.Emitting = true;
    }

    private void SetCoffeeFillPercentage(float percent)
    {
        _coffeeSprite.Scale = new Vector2(650.0f, (float)Mathf.Lerp(0.0f, 487.5f, percent));
        _coffeeSprite.Position = new Vector2(37.5f, (float)Mathf.Lerp(287.5f, 43.75f, percent));
        _warmLight.Energy = percent;
    }

    private void OnBodyEntered(Node2D body)
    {
        if (body is Scientist scientist)
        {
            // Ensure this employee doesn't already have a coffee cup.
            foreach (Node child in scientist.GetChildren())
            {
                if (child is HeldItem)
                {
                    return;
                }
            }

            GiveCoffeeToScientist(scientist);
        }
    }

    public override void _Ready()
    {
        base._Ready();

        this.BodyEntered += OnBodyEntered;
        SetCoffeeFillPercentage(_fillPercentage);
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        if (_brewEnabled == false)
        {
            return;
        }

        if (_fillPercentage < 1.0f)
        {
            _fillPercentage += (float)delta * COFFEE_FILL_RATE;
            if (_fillPercentage >= 1.0f)
            {
                _fillPercentage = 1.0f;
                SetCoffeeReady();
            }

            SetCoffeeFillPercentage(_fillPercentage);
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        base._PhysicsProcess(delta);

        _collisionShape.Disabled = !_coffeeReady;
    }
}
