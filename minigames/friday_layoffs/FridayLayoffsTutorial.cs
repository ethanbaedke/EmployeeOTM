using Godot;
using System;

/// <summary>
/// The pink slip holder runs into another scientist, passing the slip to them on the bump, and the new
/// holder is fired.
/// </summary>
public partial class FridayLayoffsTutorial : MiniGameTutorialScene
{
    // Starts with the pink slip. The first player scientist.
    [Export]
    private Scientist _holder;
    // Is handed the pink slip, then fired. The second player scientist.
    [Export]
    private Scientist _receiver;
    [Export]
    private Camera2D _camera;

    // Seconds standing still before the holder runs at the receiver.
    private const float RUN_START_TIME = 0.5f;
    // Seconds from the handoff to the firing.
    private const float FIRE_DELAY = 0.55f;
    // The "FIRED!" popup, matching the real game's but smaller, since the tutorial shows less of the world.
    private const float FIRED_POPUP_SIZE = 0.7f;
    private const float FIRED_POPUP_OFFSET_Y = -60.0f;
    private const float FIRED_POPUP_HOLD = 0.5f;

    // World units shown across the viewport. Sets the camera's zoom.
    private const float VISIBLE_WIDTH = 760.0f;

    private PackedScene _pinkSlipScene = GD.Load<PackedScene>("res://entities/pink_slip.tscn");
    private HeldItem _pinkSlip;
    private float _time = 0.0f;
    // When the slip changed hands, or below zero before then.
    private float _handoffTime = -1.0f;
    private bool _fired = false;

    public override void _Ready()
    {
        base._Ready();

        _pinkSlip = _pinkSlipScene.Instantiate<HeldItem>();
        _holder.AddChild(_pinkSlip);
        // Like the real game, the holder stuns whoever they bump into, but isn't stunned.
        _holder.CanBeStunned = false;

        _holder.ScientistCollided += (Scientist other) => OnScientistsCollided(_holder, other);
        _receiver.ScientistCollided += (Scientist other) => OnScientistsCollided(_receiver, other);

        UpdateCamera();
    }

    protected override void UpdateTutorial(float time, double delta)
    {
        _time = time;

        bool running = time >= RUN_START_TIME && _handoffTime < 0.0f;
        _holder.SetMovementDirection(running ? 1.0f : 0.0f);

        if (_fired == false && _handoffTime >= 0.0f && time >= _handoffTime + FIRE_DELAY)
        {
            FireReceiver();
        }

        UpdateCamera();
    }

    // Like the real game, the slip passes from its holder to whoever they bump into.
    private void OnScientistsCollided(Scientist scientist, Scientist other)
    {
        if (_handoffTime >= 0.0f || (scientist != _holder && other != _holder))
        {
            return;
        }

        _pinkSlip.Reparent(_receiver);
        _handoffTime = _time;
    }

    // Like the real game: the "FIRED!" popup, and the scientist disappears.
    private void FireReceiver()
    {
        _fired = true;

        ComicPopup.Show(
            this,
            _receiver.GlobalPosition + new Vector2(0.0f, FIRED_POPUP_OFFSET_Y),
            "FIRED!",
            GetPlayerPrimaryColor(1),
            FIRED_POPUP_SIZE,
            FIRED_POPUP_HOLD);

        _receiver.Visible = false;
        _receiver.ProcessMode = ProcessModeEnum.Disabled;
    }

    private void UpdateCamera()
    {
        // Set every frame, since the viewport may not have its final size yet when the scene starts.
        _camera.Zoom = Vector2.One * (GetViewportRect().Size.X / VISIBLE_WIDTH);
    }
}
