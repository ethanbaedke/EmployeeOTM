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

    private void OnBodyEntered(Node2D body)
    {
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
                return;
            }

            // Take the item.
            if (_keepItem)
            {
                // Keeps its place on screen, then slides over onto the recipient. Deferred, since this
                // runs in a physics callback.
                item.CallDeferred(Node.MethodName.Reparent, this);
                item.TargetPosition = _keptItemOffset;
            }
            else
            {
                item.QueueFree();
            }
            EmitSignal("HeldItemRecieved", scientist);
        }
    }

    public override void _Ready()
    {
        base._Ready();

        this.BodyEntered += OnBodyEntered;
    }
}
