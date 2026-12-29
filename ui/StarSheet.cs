using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot.Collections;
public partial class StarSheet : Control
{
	[Export] private VBoxContainer _nameContainer;
    [Export] private VBoxContainer _starRows;

    // Reaching this many stars wins the match. Nobody gets more.
    public const int STARS_TO_WIN = 10;
    // How far left of its place a new star starts, and how many seconds it takes to arrive.
    private const float STAR_SLIDE_DISTANCE = 120.0f;
    private const float STAR_SLIDE_DURATION = 0.4f;
    // Highlighting the rows of players going to sudden death. Each star in a row starts this many seconds after the one before it.
    // The star's yellow times this tint gives red.
    private const float HIGHLIGHT_STAGGER = 0.05f;
    private const float HIGHLIGHT_POP_SCALE = 1.5f;
    private const float HIGHLIGHT_POP_DURATION = 0.2f;
    private const float HIGHLIGHT_SETTLE_DURATION = 0.25f;
    private static readonly Color HIGHLIGHT_COLOR = new Color(1.0f, 0.2f, 0.2f, 1.0f);

    // Names are styled like the ones above the scientists' heads: each employee's primary color, outlined in their darkest one.
    public void InitializeStarSheet(MatchData matchData)
    {
        for (int i = 0; i < 4; i++)
        {
            EmployeeData employee = matchData.Employees[i];
            Label nameLabel = _nameContainer.GetChild<Label>(i);
            employee.EmpColor.StyleName(nameLabel);
            // Tournament players and AI go by their tournament names. Nobody has a name in a single game.
            bool named = employee.PlayerName.Length > 0 || employee.AIName.Length > 0;
            nameLabel.Text = named ? employee.DisplayName : $"Player {i + 1}";
            FitName(nameLabel);
        }
    }

    // Shrinks the name if it's wider than its column, so long names don't run into the stars.
    private void FitName(Label nameLabel)
    {
        // Start from the size set in the scene, not one left over from an earlier match.
        nameLabel.RemoveThemeFontSizeOverride("font_size");
        int fontSize = nameLabel.GetThemeFontSize("font_size");
        float width = nameLabel.GetThemeFont("font").GetStringSize(nameLabel.Text, fontSize: fontSize).X;
        float maxWidth = _nameContainer.Size.X;
        if (width > maxWidth)
        {
            fontSize = Mathf.Max(1, Mathf.FloorToInt(fontSize * maxWidth / width));
        }
        nameLabel.AddThemeFontSizeOverride("font_size", fontSize);
    }

    public void PlaceExistingStars(MatchData matchData)
    {
        for (int i = 0; i < 4; i++)
        {
            int numStars = matchData.Employees[i].TotalPoints;
            for (int s = 0; s < STARS_TO_WIN; s++)
            {
                GetStar(i, s).Modulate = s < numStars ? Colors.White : Colors.Transparent;
            }
        }
    }

    // Gives out the stars everyone earned in the last mini-game, one round at a time: each round, everyone still owed
    // a star gets one. Stops as soon as anyone reaches STARS_TO_WIN, even if others are still owed stars.
    // Returns everyone at STARS_TO_WIN. More than one means they're tied, and need a tiebreak. Empty if nobody has won yet.
    public async Task<Array<EmployeeData>> PlaceNewStars(MatchData matchData)
    {
        OTMLogger.Instance.Info(this, "Awarding stars.");

        int round = 0;
        bool starPlacedThisRound = true;
        while (starPlacedThisRound && matchData.Employees.Any(data => data.TotalPoints >= STARS_TO_WIN) == false)
        {
            await this.WaitSeconds(0.5f);

            round++;
            starPlacedThisRound = false;
            for (int i = 0; i < 4; i++)
            {
                EmployeeData data = matchData.Employees[i];
                if (data.PointsToAwardFromLastMiniGame >= round)
                {
                    PlaceStar(GetStar(i, data.TotalPoints));
                    data.TotalPoints++;
                    starPlacedThisRound = true;
                }
            }
        }

        Array<EmployeeData> winners = new Array<EmployeeData>(matchData.Employees.Where(data => data.TotalPoints >= STARS_TO_WIN));

        await this.WaitSeconds(1.0f);
        return winners;
    }

    // Turns the stars of the given employees red, one at a time from left to right in every row at once,
    // popping each one bigger as it changes. Returns once the last star has settled.
    public async Task HighlightRows(MatchData matchData, Array<EmployeeData> employees)
    {
        int longestRow = 0;
        for (int i = 0; i < 4; i++)
        {
            EmployeeData data = matchData.Employees[i];
            if (employees.Contains(data) == false)
            {
                continue;
            }

            int starCount = Mathf.Min(data.TotalPoints, STARS_TO_WIN);
            longestRow = Mathf.Max(longestRow, starCount);
            for (int s = 0; s < starCount; s++)
            {
                HighlightStar(GetStar(i, s), s * HIGHLIGHT_STAGGER);
            }
        }

        await this.WaitSeconds(Mathf.Max(longestRow - 1, 0) * HIGHLIGHT_STAGGER + HIGHLIGHT_POP_DURATION + HIGHLIGHT_SETTLE_DURATION);
    }

    // Pops the star up while it turns red, then settles it back to its normal size.
    private void HighlightStar(TextureRect star, float delay)
    {
        // Scale from the star's center rather than its corner.
        star.PivotOffset = star.Size / 2.0f;

        Tween tween = CreateTween();
        tween.TweenInterval(delay);
        tween.TweenProperty(star, "scale", Vector2.One * HIGHLIGHT_POP_SCALE, HIGHLIGHT_POP_DURATION)
            .SetTrans(Tween.TransitionType.Back)
            .SetEase(Tween.EaseType.Out);
        tween.Parallel().TweenProperty(star, "modulate", HIGHLIGHT_COLOR, HIGHLIGHT_POP_DURATION);
        tween.TweenProperty(star, "scale", Vector2.One, HIGHLIGHT_SETTLE_DURATION)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.InOut);
    }

    private TextureRect GetStar(int row, int index)
    {
        return _starRows.GetChild<HBoxContainer>(row).GetChild<TextureRect>(index);
    }

    // Slides the star in from the left, slowing down as it arrives, while it fades in.
    private void PlaceStar(TextureRect star)
    {
        // The row has already laid the star out, and won't move it again unless the row changes.
        Vector2 targetPosition = star.Position;
        star.Position = targetPosition - new Vector2(STAR_SLIDE_DISTANCE, 0.0f);
        star.Modulate = Colors.Transparent;

        Tween tween = CreateTween().SetParallel(true);
        tween.TweenProperty(star, "position", targetPosition, STAR_SLIDE_DURATION)
            .SetTrans(Tween.TransitionType.Cubic)
            .SetEase(Tween.EaseType.Out);
        tween.TweenProperty(star, "modulate", Colors.White, STAR_SLIDE_DURATION);
    }
}
