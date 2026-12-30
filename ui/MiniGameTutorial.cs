using Godot;
using System;
using System.Threading.Tasks;

public partial class MiniGameTutorial : Control
{
	[Export]
	private Label _nameLabel;
	[Export]
	private Label _descriptionLabel;
	// Shows the mini-game's tutorial scene, in its own world.
	[Export]
	private SubViewport _tutorialViewport;
	// Holds everything in the window, so it fades as one picture.
	[Export]
	private CanvasGroup _group;
	[Export]
	private RetroWindow _window;
	// Shows as an outline around the tutorial scene.
	[Export]
	private ColorRect _viewFrame;
	[Export]
	private ColorRect _colorRect;
	// How bright the game behind the window is while the tutorial shows. 1 is regular brightness.
	[Export(PropertyHint.Range, "0,1")]
	private float _backgroundBrightness = 0.5f;
	// The fire colored styles used for sudden death.
	[Export]
	private LabelSettings _suddenDeathDescriptionSettings;
	[Export]
	private Color _suddenDeathBodyColor = new Color(0.58f, 0.05f, 0.1f);
	[Export]
	private Color _suddenDeathTitleBarColor = new Color(1.0f, 0.5f, 0.08f);
	[Export]
	private Color _suddenDeathOutlineColor = new Color(0.2f, 0.06f, 0.05f);

	public const float MINIMUM_TIME = (T_a * 2.0f) + 2.0f;

	private const float P_i = 473.0f;
	private const float P_f = 273.0f;
	private const float T_a = 0.25f;

	private float T_t = 0.0f;

	private PackedScene _tutorialScene = null;
	// The players whose skins and colors the tutorial shows. When cycling, it takes turns showing them, one per loop.
	private EmployeeData[] _tutorialEmployees = new EmployeeData[0];
	private int _nextTutorialEmployee = 0;
	private bool _cycleTutorialEmployees = true;
	private MiniGameTutorialScene _activeTutorialScene = null;

	// With cyclePlayers off, every loop shows the players in the given order, such as a team with a set role for each.
	// With suddenDeathColors on, the window and its text are fire colored, to match sudden death.
	public void ShowTutorial(string name, string description, PackedScene tutorialScene, EmployeeData[] tutorialEmployees, bool cyclePlayers, float time, bool suddenDeathColors = false)
	{
		OTMLogger.Instance.Info(this, "Showing tutorial.");

		_nameLabel.Text = name;
		_descriptionLabel.Text = description;
		if (suddenDeathColors)
		{
			_nameLabel.AddThemeColorOverride("font_color", _suddenDeathOutlineColor);
			_nameLabel.AddThemeColorOverride("font_outline_color", _suddenDeathOutlineColor);
			_descriptionLabel.LabelSettings = _suddenDeathDescriptionSettings;
			_window.SetColors(_suddenDeathBodyColor, _suddenDeathTitleBarColor, _suddenDeathOutlineColor);
			_viewFrame.Color = _suddenDeathOutlineColor;
		}

		_tutorialScene = tutorialScene;
		_tutorialEmployees = tutorialEmployees;
		_cycleTutorialEmployees = cyclePlayers;
		_nextTutorialEmployee = 0;
		StartTutorialLoop();

		T_t = time;

		HandleInOutAnimation();
		Tween tutorialAnimTween = CreateTween();
		tutorialAnimTween.TweenMethod(Callable.From<float>(time => UpdateTutorialPosition(time)), 0.0f, T_t, T_t);
	}

	// Replaces the tutorial scene with a fresh copy, showing the next player when cycling.
	private void StartTutorialLoop()
	{
		StopTutorialScene();

		if (_tutorialScene == null)
		{
			return;
		}

		MiniGameTutorialScene scene = _tutorialScene.Instantiate<MiniGameTutorialScene>();
		scene.SetPlayers(_tutorialEmployees, _nextTutorialEmployee);
		if (_cycleTutorialEmployees && _tutorialEmployees.Length > 0)
		{
			_nextTutorialEmployee = (_nextTutorialEmployee + 1) % _tutorialEmployees.Length;
		}
		scene.LoopFinished += StartTutorialLoop;
		_tutorialViewport.AddChild(scene);
		_activeTutorialScene = scene;
	}

	private void StopTutorialScene()
	{
		if (_activeTutorialScene != null)
		{
			_activeTutorialScene.LoopFinished -= StartTutorialLoop;
			_activeTutorialScene.QueueFree();
			_activeTutorialScene = null;
		}
	}

	private async void HandleInOutAnimation()
	{
		Tween opacityIn = CreateTween();
		opacityIn.TweenProperty(_group, "self_modulate", Colors.White, T_a);
		Tween backgroundIn = CreateTween();
		backgroundIn.TweenMethod(Callable.From<float>(SetBackgroundEffect), 0.0f, 1.0f, T_a);

		await ToSignal(opacityIn, Tween.SignalName.Finished);

		await this.WaitSeconds(T_t - (2.0f * T_a));

		Tween opacityOut = CreateTween();
		opacityOut.TweenProperty(_group, "self_modulate", Colors.Transparent, T_a);
		Tween backgroundOut = CreateTween();
		backgroundOut.TweenMethod(Callable.From<float>(SetBackgroundEffect), 1.0f, 0.0f, T_a);

		await ToSignal(opacityOut, Tween.SignalName.Finished);

		// Hidden now, so stop running the tutorial scene.
		_tutorialScene = null;
		StopTutorialScene();
	}

	// Blurs and darkens the game behind the window. 0 leaves it unchanged, and 1 is the full effect.
	private void SetBackgroundEffect(float amount)
	{
		ShaderMaterial material = (ShaderMaterial)_colorRect.Material;
		material.SetShaderParameter("blur_amount", amount);
		material.SetShaderParameter("brightness", Mathf.Lerp(1.0f, _backgroundBrightness, amount));
	}

	private void UpdateTutorialPosition(float time)
	{
		_group.Position = new Vector2(_group.Position.X, Mathf.Lerp(P_i, P_f, time / T_t));
	}
}
