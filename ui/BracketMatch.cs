using Godot;
using System;
using System.Threading.Tasks;

// A box in a tournament bracket listing the names of the players in one match.
public partial class BracketMatch : Panel
{
    // Space kept between a name and each side of the box.
    private const float NAME_MARGIN = 10.0f;

    // From top to bottom.
    [Export]
    private Label[] _nameLabels = new Label[4];
    // Drawn over the normal outline. Its alpha is animated to fade the highlight in and out.
    [Export]
    private Panel _highlight;
    // Seconds for the highlight to fade in when the match is selected, and back out when it's done.
    [Export]
    private float _highlightFadeDuration = 0.6f;
    [Export]
    private Color _nameColor = Colors.White;
    [Export]
    private Color _winnerNameColor = new Color(0.4f, 1.0f, 0.45f);
    [Export]
    private Color _loserNameColor = new Color(1.0f, 0.35f, 0.3f);

    private Tween _highlightTween = null;
    private bool _highlighted = false;
    // Matches the order of _nameLabels.
    private EmployeeData[] _players = new EmployeeData[0];

    // Fades in an outline that makes the box stand out, which stays until it's stopped.
    public void StartHighlight()
    {
        _highlighted = true;
        _highlightTween?.Kill();
        _highlightTween = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _highlightTween.TweenProperty(_highlight, "modulate:a", 1.0f, _highlightFadeDuration);
    }

    // Fades the outline back out, and waits for it to finish.
    public async Task StopHighlight()
    {
        if (_highlighted == false)
        {
            return;
        }

        _highlighted = false;
        _highlightTween?.Kill();
        _highlightTween = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _highlightTween.TweenProperty(_highlight, "modulate:a", 0.0f, _highlightFadeDuration);
        await ToSignal(_highlightTween, Tween.SignalName.Finished);
    }

    // Null players haven't been decided yet, so their spots are left blank. Labels without a spot are hidden.
    public void ShowPlayers(EmployeeData[] players)
    {
        _players = players;
        for (int i = 0; i < _nameLabels.Length; i++)
        {
            _nameLabels[i].Visible = i < players.Length;
            if (i < players.Length)
            {
                ShowName(_nameLabels[i], players[i]?.DisplayName ?? "");
                _nameLabels[i].AddThemeColorOverride("font_color", _nameColor);
                _nameLabels[i].SelfModulate = Colors.White;
            }
        }
    }

    // Colors everyone's name by whether they won.
    public void ShowResults(EmployeeData[] winners)
    {
        for (int i = 0; i < _players.Length; i++)
        {
            bool won = Array.IndexOf(winners, _players[i]) != -1;
            _nameLabels[i].AddThemeColorOverride("font_color", won ? _winnerNameColor : _loserNameColor);
        }
    }

    // Adds a step to the tween that colors the names of either the winners or the losers.
    public void TweenResults(Tween tween, EmployeeData[] winners, bool showWinners, float duration)
    {
        Color color = showWinners ? _winnerNameColor : _loserNameColor;
        TweenNames(tween, "theme_override_colors/font_color", color, duration, player => (Array.IndexOf(winners, player) != -1) == showWinners);
    }

    // Adds a step to the tween that fades in the names of the given players, who must already be shown here.
    public void TweenAppear(Tween tween, EmployeeData[] players, float duration)
    {
        for (int i = 0; i < _players.Length; i++)
        {
            if (Array.IndexOf(players, _players[i]) != -1)
            {
                _nameLabels[i].SelfModulate = Colors.Transparent;
            }
        }
        TweenNames(tween, "self_modulate", Colors.White, duration, player => Array.IndexOf(players, player) != -1);
    }

    // Changes every matching player's label at the same time, as one step of the tween.
    private void TweenNames(Tween tween, string property, Color value, float duration, Predicate<EmployeeData> matches)
    {
        bool isFirst = true;
        for (int i = 0; i < _players.Length; i++)
        {
            if (matches(_players[i]))
            {
                (isFirst ? tween : tween.Parallel()).TweenProperty(_nameLabels[i], property, value, duration);
                isFirst = false;
            }
        }
    }

    // Shrinks names that are too wide for the box.
    private void ShowName(Label label, string name)
    {
        label.RemoveThemeFontSizeOverride("font_size");
        int fontSize = label.GetThemeFontSize("font_size");
        float nameWidth = label.GetThemeFont("font").GetStringSize(name, HorizontalAlignment.Left, -1.0f, fontSize).X;
        float maxWidth = Size.X - NAME_MARGIN * 2.0f;
        if (nameWidth > maxWidth)
        {
            label.AddThemeFontSizeOverride("font_size", Mathf.FloorToInt(fontSize * maxWidth / nameWidth));
        }
        label.Text = name;
    }
}
