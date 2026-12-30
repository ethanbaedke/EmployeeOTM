using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

// Shows every match of one bracket of a tournament, and optionally a box for the players who win the bracket.
// Boxes can be moved around in the scene, and the lines between them will follow.
// Players who drop in from another bracket just appear, without a line.
public partial class TournamentBracket : Control
{
    [Export]
    private BracketType _bracket = BracketType.Winners;
    // Shown with the tournament's buttons.
    [Export]
    private string _title = "";
    [Export]
    private Color _titleColor = Colors.White;
    // Ordered by round, then by match from top to bottom, the same as TournamentData.GetBracketMatches.
    [Export]
    private BracketMatch[] _matches = new BracketMatch[0];
    // Shows who won the last match of the bracket. Optional.
    [Export]
    private BracketMatch _winnersBox;
    // The tournament's buttons are centered over this match, between it and the top of the screen.
    [Export]
    private BracketMatch _matchBelowButtons;
    // For every match's window.
    [Export]
    private Color _titleBarColor = new Color(0.0f, 0.69f, 0.53f);
    // The title bar of the match that's up next, and the line leading out of each finished match.
    [Export]
    private Color _highlightColor = new Color(1.0f, 0.5804f, 0.0f);
    // For lines that haven't been filled yet.
    [Export]
    private Color _lineColor = Colors.White;
    [Export]
    private float _lineWidth = 6.0f;
    // The font used by the matches.
    [Export]
    private FontFile _font;

    // Lengths of each step when animating results, in seconds.
    [Export]
    private float _nameHighlightDuration = 0.35f;
    [Export]
    private float _lineFillDuration = 0.6f;
    [Export]
    private float _nameAppearDuration = 0.35f;
    // How long a finished match takes to darken, once its winners have moved along the line.
    [Export]
    private float _finishedFadeDuration = 0.4f;
    // Wait before the first step, and after each name's result is shown.
    [Export]
    private float _stepPause = 0.4f;

    // The tournament's index for the match in each box.
    private int[] _matchIndices = new int[0];
    // The box each match's winners go to in this bracket, and which half of it. Null if they leave the bracket.
    private BracketMatch[] _lineTargets = new BracketMatch[0];
    private int[] _lineHalves = new int[0];
    // How much of the line leading out of each match is filled, from 0 to 1.
    private float[] _lineFills = new float[0];
    private BracketMatch _highlightedMatch = null;

    // Whether the given match of the tournament is in this bracket.
    public bool HasMatch(int matchIndex)
    {
        return Array.IndexOf(_matchIndices, matchIndex) != -1;
    }

    // Shows the tournament as it was after the given number of matches, even if more have been finished since.
    public void ShowTournament(TournamentData data, int finishedMatchCount)
    {
        _matchIndices = data.GetBracketMatches(_bracket);
        if (_matchIndices.Length != _matches.Length)
        {
            GD.PushError($"{Name} has {_matches.Length} match boxes, but the {_bracket} bracket has {_matchIndices.Length} matches.");
        }

        _lineTargets = new BracketMatch[_matches.Length];
        _lineHalves = new int[_matches.Length];
        _lineFills = new float[_matches.Length];
        for (int i = 0; i < _matches.Length; i++)
        {
            // Counted in the order they're played, like on the saved tournaments screen.
            _matches[i].SetTitle($"Match {_matchIndices[i] + 1}", _titleBarColor, _highlightColor);
            _lineTargets[i] = GetFollowingBox(data, i, out _lineHalves[i]);
            ShowMatchPlayers(data, i, finishedMatchCount);
            _matches[i].ShowFinished(_matchIndices[i] < finishedMatchCount);
            if (_matchIndices[i] < finishedMatchCount)
            {
                _matches[i].ShowResults(data.GetMatchWinners(_matchIndices[i]));
                _lineFills[i] = 1.0f;
            }
        }
        _winnersBox?.SetTitle("Winners", _titleBarColor, _highlightColor);
        QueueRedraw();
    }

    // The area of the match below the tournament's buttons.
    public Rect2 GetMatchBelowButtons()
    {
        return _matchBelowButtons.GetRect();
    }

    // Has the given label show the bracket's title.
    public void ShowTitle(Label label)
    {
        label.Text = _title;
        label.AddThemeColorOverride("font_color", _titleColor);
    }

    // The box showing the given match, or null if it isn't in this bracket.
    public BracketMatch GetMatchBox(int matchIndex)
    {
        int box = Array.IndexOf(_matchIndices, matchIndex);
        return box == -1 ? null : _matches[box];
    }

    public BracketMatch[] GetMatches()
    {
        return _matches;
    }

    // How big a match is with its buttons showing. Every match is the same size.
    public Vector2 GetExpandedMatchSize()
    {
        return _matches[0].GetExpandedSize();
    }

    // Draws the text in every match with enough detail to be scaled up by the given amount.
    // Text is otherwise drawn at its normal size and then stretched, which looks pixelated.
    // Slow, since every letter is drawn again. Should only be called while the screen is black.
    // Returns the font used, for other text that's scaled up with the matches.
    public Font SetTextDetail(float scale)
    {
        FontFile font = (FontFile)_font.Duplicate();
        font.Oversampling = scale;
        font.GenerateMipmaps = true;
        foreach (BracketMatch match in _matches)
        {
            match.SetFont(font);
        }
        _winnersBox?.SetFont(font);
        return font;
    }

    // Starts highlighting the given match, if it's in this bracket.
    public void StartHighlight(int matchIndex)
    {
        int box = Array.IndexOf(_matchIndices, matchIndex);
        if (box != -1)
        {
            _highlightedMatch = _matches[box];
            _highlightedMatch.StartHighlight();
        }
    }

    // Waits for the highlighted match, if any, to finish fading out.
    public async Task StopHighlight()
    {
        if (_highlightedMatch != null)
        {
            BracketMatch highlighted = _highlightedMatch;
            _highlightedMatch = null;
            await highlighted.StopHighlight();
        }
    }

    // Shows whether each player won or lost the given match, from top to bottom,
    // then moves the winners along the line to their next match if it's in this bracket,
    // then darkens the match.
    // The bracket must already be showing every match before this one.
    public async Task PlayMatchResults(TournamentData data, int matchIndex)
    {
        int box = Array.IndexOf(_matchIndices, matchIndex);
        EmployeeData[] winners = data.GetMatchWinners(matchIndex);

        Tween resultsTween = CreateTween();
        resultsTween.TweenInterval(_stepPause);
        _matches[box].TweenResults(resultsTween, winners, _nameHighlightDuration, _stepPause);

        BracketMatch following = _lineTargets[box];
        if (following != null)
        {
            resultsTween.TweenInterval(_stepPause);
            resultsTween.TweenMethod(Callable.From((float fill) => SetLineFill(box, fill)), 0.0f, 1.0f, _lineFillDuration);
            // Added now, but their names stay invisible until the line reaches them.
            if (following == _winnersBox)
            {
                following.ShowPlayers(winners);
            }
            else
            {
                ShowMatchPlayers(data, Array.IndexOf(_matches, following), matchIndex + 1);
            }
            following.TweenAppear(resultsTween, winners, _nameAppearDuration);
        }
        else
        {
            resultsTween.TweenInterval(_stepPause);
        }
        // Once its winners have moved on, the match darkens so the matches still to play stand out.
        _matches[box].TweenFinished(resultsTween, _finishedFadeDuration);
        await ToSignal(resultsTween, Tween.SignalName.Finished);
    }

    // Leaves spots blank if they're decided by a match that isn't one of the first finishedMatchCount.
    private void ShowMatchPlayers(TournamentData data, int box, int finishedMatchCount)
    {
        _matches[box].ShowPlayers(data.GetMatchPlayers(_matchIndices[box], finishedMatchCount));

        // The winners box shows the winners of whichever match leads into it.
        if (_winnersBox != null && _lineTargets[box] == _winnersBox)
        {
            bool finished = _matchIndices[box] < finishedMatchCount;
            _winnersBox.ShowPlayers(finished ? data.GetMatchWinners(_matchIndices[box]) : new EmployeeData[TournamentData.ADVANCING_PER_MATCH]);
        }
    }

    // The box in this bracket that the winners of the match in the given box go to, or null if there isn't one.
    // Winners leaving the bracket go to the winners box, if there is one.
    private BracketMatch GetFollowingBox(TournamentData data, int box, out int half)
    {
        int followingIndex = data.GetWinnersMatch(_matchIndices[box], out half);
        int followingBox = Array.IndexOf(_matchIndices, followingIndex);
        if (followingBox != -1)
        {
            return _matches[followingBox];
        }
        return followingIndex == -1 ? null : _winnersBox;
    }

    private void SetLineFill(int box, float fill)
    {
        _lineFills[box] = fill;
        QueueRedraw();
    }

    // Returns the corners of the line from the match in the given box to the box its winners go to next.
    private Vector2[] GetLinePoints(int box)
    {
        Rect2 from = _matches[box].GetRect();
        Rect2 to = _lineTargets[box].GetRect();

        // The winners box is above or below the last match.
        if (_lineTargets[box] == _winnersBox)
        {
            if (to.Position.Y > from.Position.Y)
            {
                return new Vector2[] { new Vector2(from.GetCenter().X, from.End.Y), new Vector2(to.GetCenter().X, to.Position.Y) };
            }
            return new Vector2[] { new Vector2(from.GetCenter().X, from.Position.Y), new Vector2(to.GetCenter().X, to.End.Y) };
        }

        // Connects the sides of the boxes that face each other.
        // Players from earlier matches fill the top or bottom half of the next one.
        bool goesRight = from.GetCenter().X < to.GetCenter().X;
        float toHeight = _lineTargets[box].GetHalfCenterY(_lineHalves[box]);
        Vector2 start = new Vector2(goesRight ? from.End.X : from.Position.X, from.GetCenter().Y);
        Vector2 end = new Vector2(goesRight ? to.Position.X : to.End.X, to.Position.Y + toHeight);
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
        List<Vector2> filledPoints = new List<Vector2> { points[0] };
        for (int i = 1; i < points.Length && remaining > 0.0f; i++)
        {
            filledPoints.Add(points[i - 1].MoveToward(points[i], remaining));
            remaining -= points[i - 1].DistanceTo(points[i]);
        }

        if (filledPoints.Count > 1)
        {
            DrawPolyline(filledPoints.ToArray(), _highlightColor, _lineWidth);
        }
    }

    public override void _Draw()
    {
        base._Draw();

        for (int i = 0; i < _lineTargets.Length; i++)
        {
            if (_lineTargets[i] == null)
            {
                continue;
            }

            Vector2[] points = GetLinePoints(i);
            DrawPolyline(points, _lineColor, _lineWidth);
            DrawPartialLine(points, _lineFills[i]);
        }
    }
}
