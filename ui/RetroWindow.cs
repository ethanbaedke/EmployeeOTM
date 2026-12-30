using Godot;

// Draws a flat, retro computer window: rounded corners, even outlines, a solid drop shadow, and a title bar with icons.
// The icons are only for show. Whatever goes inside the window should be placed over GetContentRect.
// Moving, scaling or rotating the window from code takes its contents with it.
[Tool]
public partial class RetroWindow : Control
{
    // Shows as a margin around the contents.
    [Export]
    private Color _bodyColor = new Color(0.9607843f, 0.9254902f, 0.85882354f);
    [Export]
    private Color _titleBarColor = new Color(0.92941177f, 0.38039216f, 0.1764706f);
    // Used for every line, the icons and the drop shadow.
    [Export]
    private Color _outlineColor = new Color(0.34117648f, 0.19607843f, 0.1254902f);
    // Fills the contents area, and shows if the contents don't cover it.
    [Export]
    private Color _contentColor = Colors.Black;
    // Whether the contents area is outlined and filled. Without it, the contents sit directly on the body.
    [Export]
    private bool _hasContentFrame = true;
    [Export]
    private Vector2 _shadowOffset = new Vector2(14.0f, 14.0f);
    [Export]
    private float _lineWidth = 5.0f;
    [Export]
    private int _cornerRadius = 20;
    // From the sides and bottom of the window to its contents, including the outlines of both.
    [Export]
    private float _borderWidth = 22.0f;
    // From the top of the window to its contents, including the outlines above and below the title bar.
    [Export]
    private float _titleBarHeight = 62.0f;
    [Export]
    private float _iconSize = 24.0f;
    // Between the icons, and between the last one and the edge of the title bar.
    [Export]
    private float _iconSpacing = 18.0f;

    // How much the window is being scaled up by. Smoothed edges are made thinner to match, so they don't look blurry.
    private float _shownScale = 1.0f;

    public void SetShownScale(float scale)
    {
        _shownScale = scale;
        QueueRedraw();
    }

    public void SetTitleBarColor(Color color)
    {
        _titleBarColor = color;
        QueueRedraw();
    }

    public void SetColors(Color body, Color titleBar, Color outline)
    {
        _bodyColor = body;
        _titleBarColor = titleBar;
        _outlineColor = outline;
        QueueRedraw();
    }

    // The area for the window's contents, relative to the window.
    public Rect2 GetContentRect()
    {
        Vector2 topLeft = new Vector2(_borderWidth, _titleBarHeight);
        return new Rect2(topLeft, Size - topLeft - Vector2.One * _borderWidth);
    }

    // How big the window must be for its contents to have the given size.
    public Vector2 GetSizeForContent(Vector2 contentSize)
    {
        return contentSize + new Vector2(_borderWidth * 2.0f, _titleBarHeight + _borderWidth);
    }

    public override void _Draw()
    {
        base._Draw();

        // The shadow, then the outline, then everything inside it.
        Rect2 window = new Rect2(Vector2.Zero, Size);
        int innerRadius = Mathf.Max(0, _cornerRadius - Mathf.RoundToInt(_lineWidth));
        DrawRounded(new Rect2(_shadowOffset, Size), _outlineColor, _cornerRadius, _cornerRadius);
        DrawRounded(window, _outlineColor, _cornerRadius, _cornerRadius);
        DrawRounded(window.Grow(-_lineWidth), _bodyColor, innerRadius, innerRadius);

        // The line under the title bar is as wide as the window, and doubles as the top of the contents' outline.
        Rect2 titleBar = new Rect2(_lineWidth, _lineWidth, Size.X - _lineWidth * 2.0f, _titleBarHeight - _lineWidth * 2.0f);
        DrawRounded(titleBar, _titleBarColor, innerRadius, 0);
        // Its ends are hidden in the window's outline.
        DrawSmooth(new Rect2(titleBar.Position.X, titleBar.End.Y, titleBar.Size.X, _lineWidth).GrowIndividual(1.0f, 0.0f, 1.0f, 0.0f), _outlineColor);

        if (_hasContentFrame)
        {
            DrawRect(GetContentRect().Grow(_lineWidth), _outlineColor);
            DrawRect(GetContentRect(), _contentColor);
        }

        DrawIcons(titleBar);
    }

    // Minimize, maximize and close, from left to right.
    private void DrawIcons(Rect2 titleBar)
    {
        Vector2 size = Vector2.One * _iconSize;
        Vector2 step = Vector2.Right * (_iconSize + _iconSpacing);
        Vector2 closePosition = new Vector2(titleBar.End.X - _iconSpacing - _iconSize, titleBar.GetCenter().Y - _iconSize / 2.0f).Round();
        Rect2 close = new Rect2(closePosition, size);
        Rect2 maximize = new Rect2(closePosition - step, size);
        Rect2 minimize = new Rect2(closePosition - step * 2.0f, size);

        DrawSmooth(new Rect2(minimize.Position.X, minimize.End.Y - _lineWidth, _iconSize, _lineWidth), _outlineColor);
        DrawSmooth(maximize, _outlineColor);
        DrawSmooth(maximize.Grow(-_lineWidth), _titleBarColor);
        // Both strokes of the X go from corner to corner.
        Vector2 stroke = new Vector2(_iconSize * Mathf.Sqrt2, _lineWidth);
        foreach (float angle in new[] { Mathf.Pi / 4.0f, -Mathf.Pi / 4.0f })
        {
            DrawSetTransform(close.GetCenter(), angle);
            DrawSmooth(new Rect2(-stroke / 2.0f, stroke), _outlineColor);
        }
        DrawSetTransform(Vector2.Zero);
    }

    // A filled rectangle whose edges stay smooth when the window is rotated.
    // Only rectangles with rounded corners are smoothed, so its corners are rounded by the least possible.
    private void DrawSmooth(Rect2 rect, Color color)
    {
        DrawRounded(rect, color, 1, 1);
    }

    // A filled rectangle with rounded corners.
    private void DrawRounded(Rect2 rect, Color color, int topRadius, int bottomRadius)
    {
        StyleBoxFlat box = new StyleBoxFlat
        {
            BgColor = color,
            CornerRadiusTopLeft = topRadius,
            CornerRadiusTopRight = topRadius,
            CornerRadiusBottomLeft = bottomRadius,
            CornerRadiusBottomRight = bottomRadius,
            AntiAliasingSize = 1.0f / _shownScale,
        };
        DrawStyleBox(box, rect);
    }
}
