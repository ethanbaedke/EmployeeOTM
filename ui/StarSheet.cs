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
