using Godot;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

// A computer window in a tournament bracket listing the names of the players in one match.
// Names are in each player's colors. Once the match is played, the losers' names are crossed out with a red X.
public partial class BracketMatch : Control
{
    // Space kept between a name and each side of the window's contents.
    private const float NAME_MARGIN = 5.0f;
    // How big winners' names grow at the peak of their pop.
    private const float WINNER_POP_SCALE = 1.3f;
    // How much bigger an X starts before slamming down to its normal size.
    private const float CROSS_SLAM_SCALE = 2.5f;
    // The X's height, as a fraction of its name's row. It's as wide as the box allows, so it stays inside the box.
    private const float CROSS_HEIGHT = 0.95f;
    // Losers' names are dimmed to this under their X, so the X reads clearly.
    private static readonly Color LOSER_NAME_MODULATE = new Color(0.6f, 0.6f, 0.6f);
    // A finished match, and everything in it, is darkened to this once its winners have moved on.
    private static readonly Color FINISHED_MODULATE = new Color(0.68f, 0.68f, 0.68f);

    [Export]
    private RetroWindow _window;
    // In the window's title bar.
    [Export]
    private Label _title;
    // Holds the names. Fitted to the window's contents.
    [Export]
    private Control _names;
    // From top to bottom.
    [Export]
    private Label[] _nameLabels = new Label[4];
    // Under the names. Closed until the bottom of the window is expanded, and cuts off the buttons that don't fit yet.
    [Export]
    private Control _buttonRow;
    // Around the buttons, inside the row.
    [Export]
    private RetroWindow _buttonsWindow;
    [Export]
    private MenuOptionLabel _startMatchLabel;
    // To the right of start match.
    [Export]
    private MenuOptionLabel _backLabel;
    // How far the window expands to make room for the buttons.
    [Export]
    private float _buttonsHeight = 58.0f;
    // Seconds for the highlight to fade in when the match is selected, and back out when it's done.
    [Export]
    private float _highlightFadeDuration = 0.6f;

    private Tween _highlightTween = null;
    private bool _highlighted = false;
    // How far the title bar is from its normal color (0) to its highlighted color (1).
    private float _highlightAmount = 0.0f;
    private Color _titleBarColor = Colors.White;
    private Color _highlightColor = Colors.White;
    // Matches the order of _nameLabels.
    private EmployeeData[] _players = new EmployeeData[0];
    // One for each name, in the same order. They aren't children of the names, since names clip what's drawn
    // outside them, so each is kept over its name by PlaceCross.
    private CrossMark[] _crosses = new CrossMark[0];

    public MenuOptionLabel StartMatchLabel => _startMatchLabel;
    public MenuOptionLabel BackLabel => _backLabel;
    // How far the window is expanded to show its buttons, from 0 to 1.
    public float Expansion { get; private set; } = 0.0f;

    // Only the window grows, from its bottom. The match keeps its size, so the bracket's layout doesn't change.
    public void SetExpansion(float expansion)
    {
        Expansion = expansion;
        _window.OffsetBottom = _buttonsHeight * expansion;
        _buttonRow.Size = new Vector2(_buttonRow.Size.X, _buttonsHeight * expansion);
    }

    public Vector2 GetExpandedSize()
    {
        return Size + Vector2.Down * _buttonsHeight;
    }

    // The title bar changes to the highlight color while the match is highlighted.
    public void SetTitle(string title, Color titleBarColor, Color highlightColor)
    {
        _title.Text = title;
        _titleBarColor = titleBarColor;
        _highlightColor = highlightColor;
        SetHighlightAmount(_highlightAmount);
    }

    // Replaces the font of all of the match's text. The font's letters can be much more detailed than they're shown.
    public void SetFont(Font font)
    {
        List<Label> labels = new List<Label>(_nameLabels) { _title, _startMatchLabel, _backLabel };
        foreach (Label label in labels)
        {
            // Keeps detailed letters smooth while they're small.
            label.TextureFilter = TextureFilterEnum.LinearWithMipmaps;
            label.AddThemeFontOverride("font", font);
        }
    }

    // Keeps the edges of the windows sharp while the match is scaled up by the given amount.
    public void SetShownScale(float scale)
    {
        _window.SetShownScale(scale);
        _buttonsWindow.SetShownScale(scale);
    }

    // The middle of the names in the top half (0) or bottom half (1), relative to the top of the box.
    public float GetHalfCenterY(int half)
    {
        Rect2 contents = GetNamesRect();
        return contents.Position.Y + contents.Size.Y * (half == 0 ? 0.25f : 0.75f);
    }

    // Fades the title bar to its highlighted color, which stays until it's stopped.
    public void StartHighlight()
    {
        _highlighted = true;
        TweenHighlight(1.0f);
    }

    // Fades the title bar back to its normal color, and waits for it to finish.
    public async Task StopHighlight()
    {
        if (_highlighted == false)
        {
            return;
        }

        _highlighted = false;
        TweenHighlight(0.0f);
        await ToSignal(_highlightTween, Tween.SignalName.Finished);
    }

    private void TweenHighlight(float amount)
    {
        _highlightTween?.Kill();
        _highlightTween = CreateTween().SetTrans(Tween.TransitionType.Sine).SetEase(Tween.EaseType.InOut);
        _highlightTween.TweenMethod(Callable.From<float>(SetHighlightAmount), _highlightAmount, amount, _highlightFadeDuration);
    }

    private void SetHighlightAmount(float amount)
    {
        _highlightAmount = amount;
        _window.SetTitleBarColor(_titleBarColor.Lerp(_highlightColor, amount));
    }

    // Null players haven't been decided yet, so their spots are left blank. Labels without a spot are hidden.
    public void ShowPlayers(EmployeeData[] players)
    {
        _players = players;
        for (int i = 0; i < _nameLabels.Length; i++)
        {
            _nameLabels[i].Visible = i < players.Length;
            _crosses[i].Visible = false;
            if (i < players.Length)
            {
                ShowName(_nameLabels[i], players[i]?.DisplayName ?? "");
                players[i]?.EmpColor.StyleName(_nameLabels[i]);
                _nameLabels[i].SelfModulate = Colors.White;
                _nameLabels[i].Scale = Vector2.One;
                PlaceCross(i);
            }
        }
        // Hidden rows no longer take up any room.
        FitNames();
    }

    // The window's contents, without the part that expands.
    private Rect2 GetNamesRect()
    {
        return _window.GetContentRect().GrowSide(Side.Bottom, -_window.OffsetBottom);
    }

    private void FitNames()
    {
        Rect2 contents = GetNamesRect();
        _names.Position = contents.Position;
        _names.Size = contents.Size;
        _buttonRow.Position = new Vector2(contents.Position.X, contents.End.Y);
        _buttonRow.Size = new Vector2(contents.Size.X, _buttonRow.Size.Y);
    }

    // Darkens the match straight away if it's finished, or brings it back to full brightness.
    public void ShowFinished(bool finished)
    {
        Modulate = finished ? FINISHED_MODULATE : Colors.White;
    }

    // Adds a step to the tween that darkens the match, now that it's finished.
    public void TweenFinished(Tween tween, float duration)
    {
        tween.TweenProperty(this, "modulate", FINISHED_MODULATE, duration);
    }

    // Crosses out the losers right away.
    public void ShowResults(EmployeeData[] winners)
    {
        for (int i = 0; i < _players.Length; i++)
        {
            if (Array.IndexOf(winners, _players[i]) == -1)
            {
                SetCrossedOut(i, 1.0f);
            }
        }
    }

    // Adds a step to the tween for each player, from top to bottom, with a pause between them.
    // Winners' names pop, and losers' names have an X slammed onto them.
    public void TweenResults(Tween tween, EmployeeData[] winners, float duration, float pause)
    {
        for (int i = 0; i < _players.Length; i++)
        {
            if (i > 0)
            {
                tween.TweenInterval(pause);
            }

            int index = i;
            bool won = Array.IndexOf(winners, _players[i]) != -1;
            Action<float> animate = won ? progress => SetPopped(index, progress) : progress => SetCrossedOut(index, progress);
            tween.TweenMethod(Callable.From(animate), 0.0f, 1.0f, duration);
        }
    }

    // Adds a step to the tween that fades in the names of the given players, who must already be shown here.
    public void TweenAppear(Tween tween, EmployeeData[] players, float duration)
    {
        bool isFirst = true;
        for (int i = 0; i < _players.Length; i++)
        {
            if (Array.IndexOf(players, _players[i]) != -1)
            {
                Label label = _nameLabels[i];
                label.SelfModulate = Colors.Transparent;
                // Every name fades in at the same time.
                (isFirst ? tween : tween.Parallel()).TweenMethod(Callable.From((float progress) => label.SelfModulate = new Color(1.0f, 1.0f, 1.0f, progress)), 0.0f, 1.0f, duration);
                isFirst = false;
            }
        }
    }

    // Partway through popping a name, from 0 to 1. It grows and then shrinks back to its normal size.
    private void SetPopped(int index, float progress)
    {
        _nameLabels[index].Scale = Vector2.One * Mathf.Lerp(1.0f, WINNER_POP_SCALE, Mathf.Sin(progress * Mathf.Pi));
    }

    // Partway through slamming the X onto a name, from 0 (not there) to 1 (fully crossed out).
    // The X shrinks from big to its normal size, fading in quickly, while the name dims under it.
    private void SetCrossedOut(int index, float progress)
    {
        CrossMark cross = _crosses[index];
        cross.Visible = progress > 0.0f;
        float eased = (float)Tween.InterpolateValue(0.0f, 1.0f, progress, 1.0f, Tween.TransitionType.Back, Tween.EaseType.Out);
        cross.Scale = Vector2.One * Mathf.Lerp(CROSS_SLAM_SCALE, 1.0f, eased);
        cross.Modulate = new Color(1.0f, 1.0f, 1.0f, Mathf.Clamp(progress * 3.0f, 0.0f, 1.0f));
        _nameLabels[index].SelfModulate = Colors.White.Lerp(LOSER_NAME_MODULATE, progress);
    }

    // Fits the X over its name, stretched across the box inside its margins. Also has the name pop from its center.
    private void PlaceCross(int index)
    {
        Label label = _nameLabels[index];
        Vector2 size = new Vector2(_names.Size.X - NAME_MARGIN * 2.0f, label.Size.Y * CROSS_HEIGHT);
        Vector2 center = _names.Position + label.Position + label.Size / 2.0f;
        _crosses[index].Size = size;
        _crosses[index].Position = center - size / 2.0f;
        label.PivotOffset = label.Size / 2.0f;
    }

    // Shrinks names that are too wide for the box.
    private void ShowName(Label label, string name)
    {
        label.RemoveThemeFontSizeOverride("font_size");
        int fontSize = label.GetThemeFontSize("font_size");
        float nameWidth = label.GetThemeFont("font").GetStringSize(name, HorizontalAlignment.Left, -1.0f, fontSize).X;
        float maxWidth = _names.Size.X - NAME_MARGIN * 2.0f;
        if (nameWidth > maxWidth)
        {
            label.AddThemeFontSizeOverride("font_size", Mathf.FloorToInt(fontSize * maxWidth / nameWidth));
        }
        label.Text = name;
    }

    public override void _Ready()
    {
        base._Ready();

        FitNames();

        _crosses = new CrossMark[_nameLabels.Length];
        for (int i = 0; i < _nameLabels.Length; i++)
        {
            CrossMark cross = new CrossMark();
            cross.Visible = false;
            AddChild(cross);
            _crosses[i] = cross;

            // Names are laid out by their container, which can happen after they're shown.
            Label label = _nameLabels[i];
            int index = i;
            label.ItemRectChanged += () => PlaceCross(index);
        }
    }
}
