using Godot;
using System;
using System.Runtime.CompilerServices;

public partial class ColorSelector : Node2D
{
    [Export]
    private AnimationPlayer _animPlayer;
    [Export]
    private Sprite2D _backLeft;
    [Export]
    private Sprite2D _left;
    [Export]
    private Sprite2D _backRight;
    [Export]
    private Sprite2D _right;
    [Export]
    private Sprite2D _center;

    private EmployeeColor[] _colors;
    private int _colorIndex = 0;
    private bool _isShifting = false;
    private int _queuedScrollDir = 0;

    public EmployeeColor GetSelectedColor()
    {
        return _colors[_colorIndex];
    }

    // Limits the choices to the given colors, in the order given. There must be at least one.
    public void SetColors(EmployeeColor[] colors)
    {
        _colors = colors;
        _colorIndex = 0;
        UpdateColors();
    }

    public void SetSprite(Texture2D texture)
    {
        _backLeft.Texture = texture;
        _left.Texture = texture;
        _center.Texture = texture;
        _right.Texture = texture;
        _backRight.Texture = texture;
    }

    public void SetColor(EmployeeColor color)
    {
        int colorInd = -1;
        int i = 0;
        while (colorInd == -1 && i < _colors.Length)
        {
            if (_colors[i] == color)
            {
                colorInd = i;
            }
            else
            {
                i++;
            }
        }

        if (colorInd == -1)
        {
            OTMLogger.Instance.Error(this, "Attempting to set color but input color not found in list.");
        }
        else
        {
            _colorIndex = colorInd;
            UpdateColors();
        }
    }

    // Drops a scroll that's waiting for the current one to finish, so the selection can't change after it's confirmed.
    public void CancelQueuedScroll()
    {
        _queuedScrollDir = 0;
    }

	public async void ScrollLeft()
    {
        if (_isShifting)
        {
            _queuedScrollDir = -1;
            return;
        }

        _isShifting = true;
        _queuedScrollDir = 0;
        _colorIndex = (_colorIndex + 1) % _colors.Length;

        _animPlayer.Play("scroll_left");
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll, ignoreMute: true);
        await ToSignal(_animPlayer, "animation_finished");
        UpdateColors();

        _isShifting = false;
    }

    public async void ScrollRight()
    {
        if (_isShifting)
        {
            _queuedScrollDir = 1;
            return;
        }

        _isShifting = true;
        _queuedScrollDir = 0;
        _colorIndex--;
        if (_colorIndex < 0)
        {
            _colorIndex = _colors.Length - 1;
        }

        _animPlayer.Play("scroll_right");
        OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationScroll, ignoreMute: true);
        await ToSignal(_animPlayer, "animation_finished");
        UpdateColors();

        _isShifting = false;
    }

    private void UpdateColors()
    {
        _animPlayer.Seek(0, true);

        UpdateSprite(_backLeft, -2);
        UpdateSprite(_left, -1);
        UpdateSprite(_center, 0);
        UpdateSprite(_right, 1);
        UpdateSprite(_backRight, 2);
    }

    private void UpdateSprite(Sprite2D sprite, int indexOffset)
    {
        int colorIndex = _colorIndex;
        while (indexOffset > 0)
        {
            indexOffset--;
            colorIndex = (colorIndex + 1) % _colors.Length;
        }
        while (indexOffset < 0)
        {
            indexOffset++;
            colorIndex--;
            if (colorIndex < 0)
            {
                colorIndex = _colors.Length - 1;
            }
        }
        EmployeeColor empColor = _colors[colorIndex];
        ShaderMaterial mat = sprite.Material as ShaderMaterial;
        mat.SetShaderParameter("primary", empColor.PrimaryColor);
        mat.SetShaderParameter("secondary", empColor.SecondaryColor);
        mat.SetShaderParameter("tertiary", empColor.TertiaryColor);
    }

    public override void _Ready()
    {
        base._Ready();

        _colors = GameManager.EmployeeColors;
        UpdateColors();
    }

    public override void _Process(double delta)
    {
        base._Process(delta);

        // Scroll at the same speed while the footage behind a menu is in slow motion.
        _animPlayer.SpeedScale = (float)(1.0 / Mathf.Max(Engine.TimeScale, 0.001));

        if (_isShifting == false && _queuedScrollDir != 0)
        {
            if (_queuedScrollDir == -1)
            {
                ScrollLeft();
            }
            else
            {
                ScrollRight();
            }
        }
    }
}
