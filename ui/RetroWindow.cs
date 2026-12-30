using Godot;

// Draws a window like the ones in old computer interfaces: a beveled frame, a title bar and its buttons.
// Its default colors match the tan walls and brown platforms of the mini-games.
// The buttons are only for show. Whatever goes inside the window should be placed over GetContentRect.
// Moving, scaling or rotating the window from code takes its contents with it.
[Tool]
public partial class RetroWindow : Control
{
    private static readonly string[] MAXIMIZE_GLYPH =
    {
        "..####..",
        ".##..##.",
        "##....##",
        "##....##",
        "##....##",
        "##....##",
        ".##..##.",
        "..####..",
    };
    private static readonly string[] MINIMIZE_GLYPH =
    {
        "........",
        "........",
        "........",
        "........",
        "........",
        "........",
        ".######.",
        ".######.",
    };
    private static readonly string[] CLOSE_GLYPH =
    {
        "##....##",
        "###..###",
        ".######.",
        "..####..",
        "..####..",
        ".######.",
        "###..###",
        "##....##",
    };
    // From left to right.
    private static readonly string[][] BUTTON_GLYPHS = { MAXIMIZE_GLYPH, MINIMIZE_GLYPH, CLOSE_GLYPH };

    private const int GLYPH_SIZE = 8;

    [Export]
    private Color _bodyColor = new Color(0.90588236f, 0.8509804f, 0.7764706f);
    [Export]
    private Color _titleBarColor = new Color(0.41960785f, 0.35686275f, 0.29411766f);
    [Export]
    private Color _outlineColor = new Color(0.16862746f, 0.14901961f, 0.12941177f);
    // The lit top and left edges of anything raised.
    [Export]
    private Color _lightColor = new Color(0.98039216f, 0.9529412f, 0.90588236f);
    // The shaded bottom and right edges of anything raised.
    [Export]
    private Color _shadeColor = new Color(0.6f, 0.52f, 0.43f);
    // Fills the contents area, and shows if the contents don't cover it.
    [Export]
    private Color _contentColor = Colors.Black;
    // Cast on the desktop.
    [Export]
    private Color _shadowColor = new Color(0.0f, 0.0f, 0.0f, 0.35f);
    [Export]
    private Vector2 _shadowOffset = new Vector2(14.0f, 14.0f);
    // How thick each line of the bevels and outlines is.
    [Export]
    private float _lineWidth = 3.0f;
    // From the sides and bottom of the window to its contents, including the outline and bevel.
    [Export]
    private float _borderWidth = 16.0f;
    // From the top of the window to its contents. The title bar covers all of it, inside the outline.
    [Export]
    private float _titleBarHeight = 62.0f;
    // Between the title bar and its buttons.
    [Export]
    private float _buttonMargin = 10.0f;

    // The area for the window's contents, relative to the window.
    public Rect2 GetContentRect()
    {
        Vector2 topLeft = new Vector2(_borderWidth, _titleBarHeight);
        return new Rect2(topLeft, Size - topLeft - Vector2.One * _borderWidth);
    }

    public override void _Draw()
    {
        base._Draw();

        Rect2 window = new Rect2(Vector2.Zero, Size);
        DrawRect(new Rect2(_shadowOffset, Size), _shadowColor);
        DrawRect(window, _outlineColor);
        DrawRaised(window.Grow(-_lineWidth), _bodyColor);
        // Leaves room for the outline on either side of it.
        Rect2 titleBar = new Rect2(_lineWidth, _lineWidth, Size.X - _lineWidth * 2.0f, _titleBarHeight - _lineWidth * 2.0f);
        DrawRect(new Rect2(titleBar.Position, titleBar.Size + Vector2.Down * _lineWidth), _outlineColor);
        DrawRect(titleBar, _titleBarColor);
        // Outlines the contents.
        DrawRect(GetContentRect().Grow(_lineWidth), _outlineColor);
        DrawRect(GetContentRect(), _contentColor);

        float buttonSize = titleBar.Size.Y - _buttonMargin * 2.0f;
        for (int i = 0; i < BUTTON_GLYPHS.Length; i++)
        {
            float fromRight = (BUTTON_GLYPHS.Length - i) * (buttonSize + _buttonMargin);
            Vector2 position = new Vector2(titleBar.End.X - fromRight, titleBar.Position.Y + _buttonMargin);
            DrawButton(new Rect2(position, Vector2.One * buttonSize), BUTTON_GLYPHS[i]);
        }
    }

    // A filled rectangle that looks raised, lit from the top left.
    private void DrawRaised(Rect2 rect, Color color)
    {
        DrawRect(rect, _shadeColor);
        DrawRect(new Rect2(rect.Position, rect.Size - Vector2.One * _lineWidth), _lightColor);
        DrawRect(rect.Grow(-_lineWidth), color);
    }

    private void DrawButton(Rect2 rect, string[] glyph)
    {
        DrawRect(rect, _outlineColor);
        DrawRaised(new Rect2(rect.Position, rect.Size - Vector2.One * _lineWidth), _bodyColor);

        // Whole pixels, so the glyph stays sharp.
        float pixelSize = Mathf.Max(1.0f, Mathf.Floor(rect.Size.X * 0.55f / GLYPH_SIZE));
        Vector2 glyphPosition = (rect.Position + (rect.Size - Vector2.One * (_lineWidth + GLYPH_SIZE * pixelSize)) / 2.0f).Round();
        for (int y = 0; y < GLYPH_SIZE; y++)
        {
            for (int x = 0; x < GLYPH_SIZE; x++)
            {
                if (glyph[y][x] == '#')
                {
                    DrawRect(new Rect2(glyphPosition + new Vector2(x, y) * pixelSize, Vector2.One * pixelSize), _outlineColor);
                }
            }
        }
    }
}
