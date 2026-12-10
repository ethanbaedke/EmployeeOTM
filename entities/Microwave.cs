using Godot;
using System;

public partial class Microwave : Node2D
{
    [Export]
    private AnimationPlayer _animPlayer;

    [Export]
    private Sprite2D _colorSprite;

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
    }
}
