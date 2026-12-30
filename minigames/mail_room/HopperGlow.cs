using Godot;

/// <summary>A glow rising out of a hopper, which flashes when the right package lands in it.</summary>
public partial class HopperGlow : Sprite2D
{
    private const float FLASH_RISE_DURATION = 0.08f;
    private const float FLASH_FALL_DURATION = 0.5f;
    // How much brighter, more solid and taller the glow gets at the peak of a flash.
    private const float FLASH_BRIGHTNESS = 2.0f;
    private const float FLASH_OPACITY = 1.5f;
    private const float FLASH_HEIGHT = 1.2f;

    // How the glow looks when it isn't flashing.
    private Color _restModulate;
    private Vector2 _restScale;
    private Tween _flashTween = null;

    public override void _Ready()
    {
        base._Ready();

        _restModulate = Modulate;
        _restScale = Scale;
    }

    // Flashes brightly, then settles back down. Can be called again before the last flash is over.
    public void Flash()
    {
        Color flashModulate = new Color(
            _restModulate.R * FLASH_BRIGHTNESS,
            _restModulate.G * FLASH_BRIGHTNESS,
            _restModulate.B * FLASH_BRIGHTNESS,
            _restModulate.A * FLASH_OPACITY);
        Vector2 flashScale = new Vector2(_restScale.X, _restScale.Y * FLASH_HEIGHT);

        _flashTween?.Kill();
        _flashTween = CreateTween().SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        _flashTween.TweenProperty(this, "modulate", flashModulate, FLASH_RISE_DURATION);
        _flashTween.Parallel().TweenProperty(this, "scale", flashScale, FLASH_RISE_DURATION);
        _flashTween.TweenProperty(this, "modulate", _restModulate, FLASH_FALL_DURATION);
        _flashTween.Parallel().TweenProperty(this, "scale", _restScale, FLASH_FALL_DURATION);
    }
}
