using Godot;
using System;

[GlobalClass]
public partial class EmployeeColor : Resource
{
    [Export]
    public Color PrimaryColor { get; set; } = Colors.Red;
    [Export]
    public Color SecondaryColor { get; set; } = Colors.Green;
    [Export]
    public Color TertiaryColor { get; set; } = Colors.Blue;

    // Styles a player's name the way names look everywhere: the primary color, outlined in the darkest one.
    // The label needs an outline size for the outline to show.
    public void StyleName(Label label)
    {
        label.AddThemeColorOverride("font_color", PrimaryColor);
        label.AddThemeColorOverride("font_outline_color", DarkestColor);
    }

    // The same styling for a name in rich text, such as one name in a list of several.
    public string StyleNameBBCode(string name)
    {
        return $"[outline_color=#{DarkestColor.ToHtml(false)}][color=#{PrimaryColor.ToHtml(false)}]{name.Replace("[", "[lb]")}[/color][/outline_color]";
    }

    // The darkest of the three, such as for outlining text in the primary color.
    // Which one it is varies between colors, so it's picked by brightness.
    public Color DarkestColor
    {
        get
        {
            Color darkest = PrimaryColor;
            foreach (Color color in new[] { SecondaryColor, TertiaryColor })
            {
                if (color.Luminance < darkest.Luminance)
                {
                    darkest = color;
                }
            }
            return darkest;
        }
    }
}
