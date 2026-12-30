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
	[Export]
	private PanelContainer _tutorialContainer;
	[Export]
	private ColorRect _colorRect;
	// The fire colored styles used for sudden death.
	[Export]
	private LabelSettings _suddenDeathNameSettings;
	[Export]
	private LabelSettings _suddenDeathDescriptionSettings;
	[Export]
	private StyleBox _suddenDeathPanelStyle;

	public const float MINIMUM_TIME = (T_a * 2.0f) + 2.0f;

	private const float P_i = 505.0f;
	private const float P_f = 305.0f;
	private const float T_a = 0.25f;

	private float T_t = 0.0f;

	private PackedScene _tutorialScene = null;
	// The players whose skins and colors the tutorial shows. When cycling, it takes turns showing them, one per loop.
	private EmployeeData[] _tutorialEmployees = new EmployeeData[0];
	private int _nextTutorialEmployee = 0;
	private bool _cycleTutorialEmployees = true;
	private MiniGameTutorialScene _activeTutorialScene = null;

	// With cyclePlayers off, every loop shows the players in the given order, such as a team with a set role for each.
	// With suddenDeathColors on, the panel and its text are fire colored, to match sudden death.
	public void ShowTutorial(string name, string description, PackedScene tutorialScene, EmployeeData[] tutorialEmployees, bool cyclePlayers, float time, bool suddenDeathColors = false)
	{
		OTMLogger.Instance.Info(this, "Showing tutorial.");

		_nameLabel.Text = name;
		_descriptionLabel.Text = description;
		if (suddenDeathColors)
		{
			_nameLabel.LabelSettings = _suddenDeathNameSettings;
			_descriptionLabel.LabelSettings = _suddenDeathDescriptionSettings;
			_tutorialContainer.AddThemeStyleboxOverride("panel", _suddenDeathPanelStyle);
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
		opacityIn.TweenProperty(_tutorialContainer, "modulate", Colors.White, T_a);
		Tween blurIn = CreateTween();
		blurIn.TweenMethod(Callable.From<float>(blur => (_colorRect.Material as ShaderMaterial).SetShaderParameter("blur_amount", blur)), 0.0f, 1.0f, T_a);

		await ToSignal(opacityIn, Tween.SignalName.Finished);

		await this.WaitSeconds(T_t - (2.0f * T_a));

		Tween opacityOut = CreateTween();
		opacityOut.TweenProperty(_tutorialContainer, "modulate", Colors.Transparent, T_a);
		Tween blurOut = CreateTween();
		blurOut.TweenMethod(Callable.From<float>(blur => (_colorRect.Material as ShaderMaterial).SetShaderParameter("blur_amount", blur)), 1.0f, 0.0f, T_a);

		await ToSignal(opacityOut, Tween.SignalName.Finished);

		// Hidden now, so stop running the tutorial scene.
		_tutorialScene = null;
		StopTutorialScene();
	}

	private void UpdateTutorialPosition(float time)
	{
		_tutorialContainer.Position = new Vector2(_tutorialContainer.Position.X, Mathf.Lerp(P_i, P_f, time / T_t));
	}
}
