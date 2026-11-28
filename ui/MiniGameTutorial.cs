using Godot;
using System;
using System.Threading.Tasks;

public partial class MiniGameTutorial : Control
{
    [Export]
    private Label _nameLabel;
    [Export]
    private Label _descriptionLabel;
    [Export]
    private VideoStreamPlayer _videoPlayer;
    [Export]
    private PanelContainer _tutorialContainer;
    [Export]
    private ColorRect _colorRect;

    public const float MINIMUM_TIME = (T_a * 2.0f) + 2.0f;

    private const float P_i = 505.0f;
    private const float P_f = 305.0f;
    private const float T_a = 0.25f;

    private float T_t = 0.0f;

	public void ShowTutorial(string name, string description, VideoStreamTheora video, float time)
    {
        OTMLogger.Instance.Info(this, "Showing tutorial.");

        _nameLabel.Text = name;
        _descriptionLabel.Text = description;
        _videoPlayer.Stream = video;
        if (_videoPlayer.Stream != null)
        {
            _videoPlayer.Play();
        }

        T_t = time;

        HandleInOutAnimation();
        Tween tutorialAnimTween = CreateTween();
        tutorialAnimTween.TweenMethod(Callable.From<float>(time => UpdateTutorialPosition(time)), 0.0f, T_t, T_t);
    }

    private async void HandleInOutAnimation()
    {
        Tween opacityIn = CreateTween();
        opacityIn.TweenProperty(_tutorialContainer, "modulate", Colors.White, T_a);
        Tween blurIn = CreateTween();
        blurIn.TweenMethod(Callable.From<float>(blur => (_colorRect.Material as ShaderMaterial).SetShaderParameter("blur_amount", blur)), 0.0f, 1.0f, T_a);

        await ToSignal(opacityIn, Tween.SignalName.Finished);

        await ToSignal(GetTree().CreateTimer(T_t - (2.0f * T_a)), SceneTreeTimer.SignalName.Timeout);

        Tween opacityOut = CreateTween();
        opacityOut.TweenProperty(_tutorialContainer, "modulate", Colors.Transparent, T_a);
        Tween blurOut = CreateTween();
        blurOut.TweenMethod(Callable.From<float>(blur => (_colorRect.Material as ShaderMaterial).SetShaderParameter("blur_amount", blur)), 1.0f, 0.0f, T_a);

        await ToSignal(opacityOut, Tween.SignalName.Finished);
    }

    private void UpdateTutorialPosition(float time)
    {
        _tutorialContainer.Position = new Vector2(_tutorialContainer.Position.X, Mathf.Lerp(P_i, P_f, time / T_t));
    }
}
