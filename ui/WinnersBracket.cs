using Godot;
using System;
using System.Threading.Tasks;

// Shows every round of the winners bracket. The left and right halves meet in the middle.
// Boxes can be moved around in the scene, and the lines between them will follow.
public partial class WinnersBracket : Control
{
    // Ordered by round, then by match: 8, 4, 2, 1, then the players who won the bracket.
    // The index of a box is the index of its match in TournamentData.
    [Export]
    private BracketMatch[] _matches = new BracketMatch[16];
    [Export]
    private Color _lineColor = Colors.White;
    // Fills the line leading out of a match once it's finished.
    [Export]
    private Color _finishedLineColor = new Color(1.0f, 0.82f, 0.25f);
    [Export]
    private float _lineWidth = 6.0f;

    // Lengths of each step when animating results, in seconds.
    [Export]
    private float _nameHighlightDuration = 0.35f;
    [Export]
    private float _lineFillDuration = 0.6f;
    [Export]
    private float _nameAppearDuration = 0.35f;
    // Wait before the first step, and after each group of names is highlighted.
    [Export]
    private float _stepPause = 0.4f;

    // How much of the line leading out of each match is filled, from 0 to 1.
    private float[] _lineFills = new float[0];
    private BracketMatch _highlightedMatch = null;

    // Shows the tournament as it was after the given number of matches, even if more have been finished since.
    public void ShowTournament(TournamentData data, int finishedMatchCount)
    {
        _lineFills = new float[_matches.Length - 1];
        for (int i = 0; i < _matches.Length; i++)
        {
            ShowMatchPlayers(data, i, finishedMatchCount);
            if (i < finishedMatchCount)
            {
                _matches[i].ShowResults(data.GetMatchWinners(i));
                _lineFills[i] = 1.0f;
            }
        }
        QueueRedraw();
    }

    // Moves the highlight to the match at the given index, once it has faded out of the last one.
    // Nothing is highlighted if the bracket is finished.
    public async Task HighlightMatch(int matchIndex)
    {
        if (_highlightedMatch != null)
        {
            await _highlightedMatch.StopHighlight();
            _highlightedMatch = null;
        }

        // The last box is for the winners, so it isn't a match.
        if (matchIndex < _matches.Length - 1)
        {
            _highlightedMatch = _matches[matchIndex];
            _highlightedMatch.StartHighlight();
        }
    }

    // Shows who won the given match, then who lost, then moves the winners along the line to their next match.
    // The bracket must already be showing every match before this one.
    public async Task PlayMatchResults(TournamentData data, int matchIndex)
    {
        EmployeeData[] winners = data.GetMatchWinners(matchIndex);
        int followingIndex = TournamentData.GetFollowingMatchIndex(matchIndex);

        Tween resultsTween = CreateTween();
        resultsTween.TweenInterval(_stepPause);
        _matches[matchIndex].TweenResults(resultsTween, winners, true, _nameHighlightDuration);
        resultsTween.TweenInterval(_stepPause);
        _matches[matchIndex].TweenResults(resultsTween, winners, false, _nameHighlightDuration);
        resultsTween.TweenInterval(_stepPause);
        resultsTween.TweenMethod(Callable.From((float fill) => SetLineFill(matchIndex, fill)), 0.0f, 1.0f, _lineFillDuration);
        // Added now, but their names stay invisible until the line reaches them.
        ShowMatchPlayers(data, followingIndex, matchIndex + 1);
        _matches[followingIndex].TweenAppear(resultsTween, winners, _nameAppearDuration);
        await ToSignal(resultsTween, Tween.SignalName.Finished);
    }

    // Leaves spots blank if they're decided by a match that isn't one of the first finishedMatchCount.
    private void ShowMatchPlayers(TournamentData data, int matchIndex, int finishedMatchCount)
    {
        EmployeeData[] players = data.GetMatchPlayers(matchIndex);
        for (int i = finishedMatchCount; i < _matches.Length - 1; i++)
        {
            if (TournamentData.GetFollowingMatchIndex(i) == matchIndex)
            {
                int firstSpot = i % 2 * TournamentData.ADVANCING_PER_MATCH;
                Array.Clear(players, firstSpot, TournamentData.ADVANCING_PER_MATCH);
            }
        }
        _matches[matchIndex].ShowPlayers(players);
    }

    private void SetLineFill(int matchIndex, float fill)
    {
        _lineFills[matchIndex] = fill;
        QueueRedraw();
    }

    // Returns the corners of the line from the given match to the one its winners play in next.
    private Vector2[] GetLinePoints(int matchIndex)
    {
        Rect2 from = _matches[matchIndex].GetRect();
        Rect2 to = _matches[TournamentData.GetFollowingMatchIndex(matchIndex)].GetRect();

        // The winners are shown above the final match.
        if (matchIndex == _matches.Length - 2)
        {
            return new Vector2[] { new Vector2(from.GetCenter().X, from.Position.Y), new Vector2(to.GetCenter().X, to.End.Y) };
        }

        // Connects the sides of the boxes that face each other.
        // Two matches feed each match in the next round. The first fills its top half, and the second its bottom half.
        bool goesRight = from.GetCenter().X < to.GetCenter().X;
        float toHeight = matchIndex % 2 == 0 ? 0.25f : 0.75f;
        Vector2 start = new Vector2(goesRight ? from.End.X : from.Position.X, from.GetCenter().Y);
        Vector2 end = new Vector2(goesRight ? to.Position.X : to.End.X, to.Position.Y + to.Size.Y * toHeight);
        float middleX = (start.X + end.X) / 2.0f;
        return new Vector2[] { start, new Vector2(middleX, start.Y), new Vector2(middleX, end.Y), end };
    }

    // Draws the first part of a line. The fill is how much of its length to draw, from 0 to 1.
    private void DrawPartialLine(Vector2[] points, float fill)
    {
        float length = 0.0f;
        for (int i = 1; i < points.Length; i++)
        {
            length += points[i - 1].DistanceTo(points[i]);
        }

        float remaining = length * fill;
        System.Collections.Generic.List<Vector2> filledPoints = new System.Collections.Generic.List<Vector2> { points[0] };
        for (int i = 1; i < points.Length && remaining > 0.0f; i++)
        {
            filledPoints.Add(points[i - 1].MoveToward(points[i], remaining));
            remaining -= points[i - 1].DistanceTo(points[i]);
        }

        if (filledPoints.Count > 1)
        {
            DrawPolyline(filledPoints.ToArray(), _finishedLineColor, _lineWidth);
        }
    }

    public override void _Draw()
    {
        base._Draw();

        for (int i = 0; i < _matches.Length - 1; i++)
        {
            Vector2[] points = GetLinePoints(i);
            DrawPolyline(points, _lineColor, _lineWidth);
            if (i < _lineFills.Length)
            {
                DrawPartialLine(points, _lineFills[i]);
            }
        }
    }
}
