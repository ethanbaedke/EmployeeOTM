using Godot;
using System;

public partial class HeldItemRecipient : Area2D
{
    [Signal]
    public delegate void HeldItemRecievedEventHandler(Scientist deliverer);

    // When true, a delivered item moves onto the recipient instead of disappearing.
    [Export]
    private bool _keepItem = false;
    // Where a kept item settles, relative to the recipient. Items are placed for a scientist's
    // height, so a recipient of a different size can move them up or down.
    [Export]
    private Vector2 _keptItemOffset = Vector2.Zero;
    // Seconds a kept item takes to be used up, after which it's freed. No more items are taken until then.
    // Zero keeps items forever, and never stops taking them.
    [Export]
    private float _consumeDuration = 0.0f;
    // How the recipient, and the item it's consuming, are tinted while it can't take another item.
    [Export]
    private Color _busyModulate = new Color(0.6f, 0.6f, 0.6f);
    // Seconds to tint and untint.
    private const float BUSY_TINT_DURATION = 0.2f;

    private bool _consuming = false;

    private void OnBodyEntered(Node2D body)
    {
        TryTakeItem(body);
    }

    // Takes the item the body is holding, if it's a scientist holding one. Returns whether an item was taken.
    private bool TryTakeItem(Node2D body)
    {
        if (_consuming)
        {
            return false;
        }

        if (body is Scientist scientist)
        {
            // Check if the employee has a held item.
            HeldItem item = null;
            foreach (Node child in scientist.GetChildren())
            {
                if (child is HeldItem heldItem)
                {
                    item = heldItem;
                    break;
                }
            }

            if (item == null)
            {
                return false;
            }

            // Take the item.
            if (_keepItem)
            {
                // Keeps its place on screen, then slides over onto the recipient. Deferred, since this
                // runs in a physics callback.
                item.CallDeferred(Node.MethodName.Reparent, this);
                item.TargetPosition = _keptItemOffset;
                if (_consumeDuration > 0.0f)
                {
                    _consuming = true;
                    // Deferred so it starts once the item has moved over.
                    Callable.From(() => ConsumeItem(item)).CallDeferred();
                }
            }
            else
            {
                item.QueueFree();
            }
            EmitSignal("HeldItemRecieved", scientist);
            return true;
        }
        return false;
    }

    private async void ConsumeItem(HeldItem item)
    {
        CreateTween().TweenProperty(this, "modulate", _busyModulate, BUSY_TINT_DURATION);
        await item.Consume(_consumeDuration);
        _consuming = false;
        CreateTween().TweenProperty(this, "modulate", Colors.White, BUSY_TINT_DURATION);

        // Anyone who walked in while the item was being used up won't enter again, so check who's already here.
        if (Monitoring)
        {
            foreach (Node2D body in GetOverlappingBodies())
            {
                if (TryTakeItem(body))
                {
                    break;
                }
            }
        }
    }

    public override void _Ready()
    {
        base._Ready();

        this.BodyEntered += OnBodyEntered;
    }
}
