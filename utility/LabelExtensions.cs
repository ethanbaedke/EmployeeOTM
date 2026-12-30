using Godot;

public static class LabelExtensions
{
    /// <summary>
    /// Shrinks the label's text if it's wider than maxWidth. The normal size must come from a theme, not a font size
    /// override on the label, since this replaces the override each time.
    /// </summary>
    public static void FitTextToWidth(this Label label, float maxWidth)
    {
        // Start from the normal size, not one left over from an earlier call.
        label.RemoveThemeFontSizeOverride("font_size");
        int fontSize = label.GetThemeFontSize("font_size");
        float width = label.GetThemeFont("font").GetStringSize(label.Text, fontSize: fontSize).X;
        if (width > maxWidth)
        {
            label.AddThemeFontSizeOverride("font_size", Mathf.Max(1, Mathf.FloorToInt(fontSize * maxWidth / width)));
        }
    }
}
