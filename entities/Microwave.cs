using Godot;
using System;

public partial class Microwave : Node2D
{
    [Export]
    private AnimationPlayer _animPlayer;

    [Export]
    private Sprite2D _colorSprite;

    // Glow around the microwave in its owner's colour. Off until the microwave turns on; its brightness
    // is animated by the "start" and "on" animations.
    [Export]
    private PointLight2D _light;

	public async void TurnOn()
    {
        _animPlayer.Play("start");
        await ToSignal(_animPlayer, AnimationPlayer.SignalName.AnimationFinished);
        _animPlayer.Play("on");
    }

    public void SetColor(Color color)
    {
        GradientTexture1D tex = _colorSprite.Texture as GradientTexture1D;
        tex.Gradient.SetColor(0, color);
        _light.Color = color;
    }
}
