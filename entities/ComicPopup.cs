using Godot;
using System;

/// <summary>
/// A comic-book action popup: bold outlined text (or an icon) on a starburst that slams down onto the screen,
/// squashes on impact, holds, then pops away and frees itself. Runs in real time, so slow motion
/// doesn't drag it out.
/// </summary>
public partial class ComicPopup : Node2D
{
    // Draw in front of the map outline (z 2).
    private const int Z_INDEX = 3;

    // Text and starburst, at a size of 1.
    private const int FONT_SIZE = 72;
    private const int OUTLINE_SIZE = 20;
    // Icon (in place of text): its longest side, and its outline's thickness and smoothness.
    private const float ICON_SIZE = 150.0f;
    private const float ICON_OUTLINE_SIZE = 10.0f;
    private const int ICON_OUTLINE_STEPS = 16;
    private const int BURST_SPIKE_COUNT = 12;
    private const float BURST_OUTER_RADIUS = 200.0f;
    private const float BURST_INNER_RADIUS = 140.0f;
    private const float BURST_Y_SQUASH = 0.6f;
    private const float BURST_OUTLINE_SIZE = 10.0f;

    // Animation, in real seconds.
    private const float SLAM_DURATION = 0.1f;
    private const float SETTLE_DURATION = 0.2f;
    private const float EXIT_DURATION = 0.15f;
    private const float SLAM_START_SCALE = 3.5f;
    private const float SLAM_START_ROTATION = -0.5f;
    private const float TILT = -0.14f;
    private static readonly Vector2 SQUASH_SCALE = new Vector2(1.25f, 0.8f);

    /// <summary>Time the popup takes, not counting its hold.</summary>
    public const float ANIMATION_DURATION = SLAM_DURATION + SETTLE_DURATION + EXIT_DURATION;

    /// <summary>
    /// Creates a popup centred on globalPosition, as a child of parent, and plays it.
    /// Size scales the whole popup (1 is full size). The popup stays still for holdDuration seconds
    /// between landing and popping away. onImpact, if given, runs the moment it lands.
    /// </summary>
    public static ComicPopup Show(Node parent, Vector2 globalPosition, string text, Color burstColor, float size, float holdDuration, Action onImpact = null)
    {
        return Show(parent, globalPosition, CreateLabel(text), burstColor, size, holdDuration, onImpact);
    }

    /// <summary>
    /// Same as the text version, but shows an icon (such as a check mark) with a bold black outline
    /// in place of the text.
    /// </summary>
    public static ComicPopup Show(Node parent, Vector2 globalPosition, Texture2D icon, Color burstColor, float size, float holdDuration, Action onImpact = null)
    {
        return Show(parent, globalPosition, CreateIcon(icon), burstColor, size, holdDuration, onImpact);
    }

    private static ComicPopup Show(Node parent, Vector2 globalPosition, Node centrePiece, Color burstColor, float size, float holdDuration, Action onImpact)
    {
        ComicPopup popup = new ComicPopup();
        parent.AddChild(popup);
        popup.GlobalPosition = globalPosition;
        popup.Build(centrePiece, burstColor, size);
        popup.Play(holdDuration, onImpact);
        return popup;
    }

    private Node2D _burst;

    // Centre piece is the text or icon shown on the burst, centred on the origin.
    private void Build(Node centrePiece, Color burstColor, float size)
    {
        ZIndex = Z_INDEX;

        // Holds the size, so the animation can scale the popup itself from 1.
        Node2D content = new Node2D();
        content.Scale = Vector2.One * size;
        AddChild(content);

        _burst = CreateBurst(burstColor);
        content.AddChild(_burst);

        content.AddChild(centrePiece);
        if (centrePiece is Label label)
        {
            // Centre the label on the popup. Its size is only known once it's in the tree.
            label.ResetSize();
            label.Position = -label.Size / 2.0f;
        }
    }

    private static Label CreateLabel(string text)
    {
        Label label = new Label();
        label.Text = text;
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Center;
        label.AddThemeFontSizeOverride("font_size", FONT_SIZE);
        label.AddThemeColorOverride("font_color", Colors.White);
        label.AddThemeColorOverride("font_outline_color", Colors.Black);
        label.AddThemeConstantOverride("outline_size", OUTLINE_SIZE);
        return label;
    }

    // Builds the icon, scaled to ICON_SIZE, over a black silhouette of itself pushed out in every
    // direction to give it a bold outline like the text's.
    private static Node2D CreateIcon(Texture2D texture)
    {
        Node2D icon = new Node2D();
        float iconScale = ICON_SIZE / Mathf.Max(texture.GetWidth(), texture.GetHeight());

        for (int i = 0; i < ICON_OUTLINE_STEPS; i++)
        {
            float angle = Mathf.Tau * i / ICON_OUTLINE_STEPS;
            Sprite2D outline = new Sprite2D();
            outline.Texture = texture;
            outline.Scale = Vector2.One * iconScale;
            outline.Position = Vector2.FromAngle(angle) * ICON_OUTLINE_SIZE;
            // Multiplying by black leaves a flat black silhouette.
            outline.SelfModulate = Colors.Black;
            icon.AddChild(outline);
        }

        Sprite2D fill = new Sprite2D();
        fill.Texture = texture;
        fill.Scale = Vector2.One * iconScale;
        icon.AddChild(fill);

        return icon;
    }

    private void Play(float holdDuration, Action onImpact)
    {
        // Start big, transparent and over-rotated, so it slams down onto the screen.
        Scale = Vector2.One * SLAM_START_SCALE;
        Rotation = SLAM_START_ROTATION;
        Modulate = new Color(1.0f, 1.0f, 1.0f, 0.0f);
        _burst.Scale = Vector2.Zero;

        Tween tween = CreateTween();
        tween.SetIgnoreTimeScale(true);

        // Slam in, speeding up into the impact.
        tween.TweenProperty(this, "scale", Vector2.One, SLAM_DURATION)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(this, "rotation", TILT, SLAM_DURATION)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Parallel().TweenProperty(this, "modulate:a", 1.0f, SLAM_DURATION * 0.5f);

        if (onImpact != null)
        {
            tween.TweenCallback(Callable.From(onImpact));
        }

        // Squash flat on impact, then spring back.
        tween.TweenProperty(this, "scale", SQUASH_SCALE, SETTLE_DURATION * 0.3f)
            .SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(this, "scale", Vector2.One, SETTLE_DURATION * 0.7f)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);

        tween.TweenInterval(Mathf.Max(holdDuration, 0.0f));

        // Pop out.
        tween.TweenProperty(this, "scale", Vector2.Zero, EXIT_DURATION)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.In);

        tween.TweenCallback(Callable.From(QueueFree));

        // The burst pops out from behind the text on impact.
        Tween burstTween = _burst.CreateTween();
        burstTween.SetIgnoreTimeScale(true);
        burstTween.TweenInterval(SLAM_DURATION);
        burstTween.TweenProperty(_burst, "scale", Vector2.One, SETTLE_DURATION)
            .SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
    }

    // Builds a comic-book starburst as a black outline polygon with a coloured fill on top.
    private static Node2D CreateBurst(Color fillColor)
    {
        Node2D burst = new Node2D();

        Polygon2D outline = new Polygon2D();
        outline.Color = Colors.Black;
        outline.Polygon = CreateBurstPoints(BURST_OUTLINE_SIZE);
        burst.AddChild(outline);

        Polygon2D fill = new Polygon2D();
        fill.Color = fillColor;
        fill.Polygon = CreateBurstPoints(0.0f);
        burst.AddChild(fill);

        return burst;
    }

    // Alternates long spikes and short notches around an ellipse. Grow pushes every point outward.
    private static Vector2[] CreateBurstPoints(float grow)
    {
        int pointCount = BURST_SPIKE_COUNT * 2;
        Vector2[] points = new Vector2[pointCount];
        for (int i = 0; i < pointCount; i++)
        {
            float angle = Mathf.Tau * i / pointCount;
            bool isSpike = i % 2 == 0;
            float radius = (isSpike ? BURST_OUTER_RADIUS : BURST_INNER_RADIUS) + grow;
            points[i] = new Vector2(Mathf.Cos(angle) * radius, Mathf.Sin(angle) * radius * BURST_Y_SQUASH);
        }
        return points;
    }
}
