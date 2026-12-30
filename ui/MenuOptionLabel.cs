using Godot;
using System;

// A selectable menu label that grows and changes color when highlighted.
public partial class MenuOptionLabel : Label
{
    [Export]
    private Color _normalColor = Colors.White;
    [Export]
    private Color _highlightColor = new Color(1.0f, 0.82f, 0.25f);
    [Export]
    private float _highlightScale = 1.2f;
    [Export]
    private float _tweenDuration = 0.12f;

    private Tween _highlightTween = null;
    private Container _container = null;

    public bool Highlighted { get; private set; } = false;

    // Instant skips the animation. Must be called after this is in the tree.
    public void SetHighlighted(bool highlighted, bool instant = false)
    {
        if (highlighted == Highlighted)
        {
            return;
        }
        Highlighted = highlighted;

        _highlightTween?.Kill();
        if (instant)
        {
            Scale = Vector2.One * (highlighted ? _highlightScale : 1.0f);
            AddThemeColorOverride("font_color", highlighted ? _highlightColor : _normalColor);
            return;
        }

        // Ignore time scale so the camera's slow motion doesn't slow the menu.
        _highlightTween = CreateTween().SetIgnoreTimeScale(true).SetParallel(true);
        _highlightTween.TweenProperty(this, "scale", Vector2.One * (highlighted ? _highlightScale : 1.0f), _tweenDuration)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        _highlightTween.TweenProperty(this, "theme_override_colors/font_color", highlighted ? _highlightColor : _normalColor, _tweenDuration);
    }

    public override void _Ready()
    {
        base._Ready();

        AddThemeColorOverride("font_color", _normalColor);

        // Scale from the center.
        Resized += OnResized;
        OnResized();
    }

    public override void _EnterTree()
    {
        base._EnterTree();

        _container = GetParent() as Container;
        if (_container != null)
        {
            _container.SortChildren += OnContainerSorted;
        }
    }

    public override void _ExitTree()
    {
        base._ExitTree();

        if (_container != null)
        {
            _container.SortChildren -= OnContainerSorted;
            _container = null;
        }
    }

    // Containers reset the scale of their children whenever they lay them out, such as when the text changes.
    private void OnContainerSorted()
    {
        if (_highlightTween == null || _highlightTween.IsRunning() == false)
        {
            Scale = Vector2.One * (Highlighted ? _highlightScale : 1.0f);
        }
    }

    private void OnResized()
    {
        PivotOffset = Size / 2.0f;
    }
}
