using Godot;
using System;

/// <summary>
/// A scientist stands still on one of sudden death's platforms. It turns red and disappears, and they fall.
/// The platform is the real one, so it lasts as long as it does in the game.
/// </summary>
public partial class SuddenDeathTutorial : MiniGameTutorialScene
{
    // The first player scientist.
    [Export]
    private Scientist _scientist;
    [Export]
    private Camera2D _camera;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;

    public override void _Ready()
    {
        base._Ready();
        UpdateCamera();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        _scientist.SetMovementDirection(0.0f);
        UpdateCamera();
    }

    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);
    }
}
