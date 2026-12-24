using Godot;
using System;
using System.Threading.Tasks;

public partial class HeldItem : Node2D
{
    [Export]
    private Node2D _spriteParent;
    // Faded from the top down while the item is consumed. Must use the consume_fade shader. Optional.
    [Export]
    private Sprite2D _consumeSprite;
    // Removed as soon as the item starts being consumed, such as effects that only show while it's carried.
    [Export]
    private Node[] _removedWhenConsumed = new Node[0];

    /// <summary>Where the item settles, relative to whatever holds it. It slides there each frame.</summary>
    public Vector2 TargetPosition { get; set; } = Vector2.Zero;

    /// <summary>
    /// Fades the item away from the top down over the given number of seconds, like it's being used up, then frees it.
    /// </summary>
    public async Task Consume(float duration)
    {
        foreach (Node node in _removedWhenConsumed)
        {
            node.QueueFree();
        }

        if (_consumeSprite?.Material is ShaderMaterial material)
        {
            Tween consumeTween = CreateTween();
            consumeTween.TweenMethod(Callable.From((float progress) => material.SetShaderParameter("progress", progress)), 0.0f, 1.0f, duration);
            await ToSignal(consumeTween, Tween.SignalName.Finished);
        }
        else
        {
            await ToSignal(GetTree().CreateTimer(duration, false), SceneTreeTimer.SignalName.Timeout);
        }
        QueueFree();
    }

    public override void _Ready()
    {
        _spriteParent.Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);
        Vector2 targetPosition = _spriteParent.Position;
        _spriteParent.Position = new Vector2(_spriteParent.Position.X, _spriteParent.Position.Y + 32.0f);

        Tween opacityTween = CreateTween();
        opacityTween.SetIgnoreTimeScale();
        opacityTween.TweenProperty(_spriteParent, "modulate", new Color(1.0f, 1.0f, 1.0f, 1.0f), OtmAudioManager.Instance.GetBeatTime() * 0.5f);

        Tween positionTween = CreateTween();
        positionTween.SetIgnoreTimeScale();
        positionTween.TweenProperty(_spriteParent, "position", targetPosition, OtmAudioManager.Instance.GetBeatTime())
        .SetEase(Tween.EaseType.Out)
        .SetTrans(Tween.TransitionType.Spring);
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        Position = Position.MoveToward(TargetPosition, Position.DistanceTo(TargetPosition) * (float)delta * 20.0f);
    }
}
