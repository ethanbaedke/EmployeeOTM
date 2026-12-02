using Godot;
using System;

public partial class DisappearingPlatform : StaticBody2D
{
    [Export]
    private Area2D _hitbox;

    private const float WARN_DURATION = 2.0f;
    private const float FADE_DURATION = 0.5f;

    private bool _disappearing = false;

    private async void HandleDisappear()
    {
        if (_disappearing)
        {
            return;
        }

        _disappearing = true;
        Tween warnTween = CreateTween();
        warnTween.TweenProperty(this, "modulate", Colors.Red, WARN_DURATION);
        await ToSignal(warnTween, Tween.SignalName.Finished);
        Tween fadeTween = CreateTween();
        fadeTween.TweenProperty(this, "modulate", Colors.Transparent, FADE_DURATION);
        await ToSignal(fadeTween, Tween.SignalName.Finished);

        this.QueueFree();
    }

    private void OnHitboxBodyEntered(Node2D body)
    {
        if (body is Scientist)
        {
            HandleDisappear();
        }
    }

	public override void _Ready()
    {
        _hitbox.BodyEntered += OnHitboxBodyEntered;
    }
}
