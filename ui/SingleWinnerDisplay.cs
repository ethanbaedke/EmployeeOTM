using Godot;
using System;
using System.Threading.Tasks;

public partial class SingleWinnerDisplay : Control
{
	[Signal]
	public delegate void ContinuePressedEventHandler();

	[Export]
	private TextureRect _winnerCircle;
	[Export]
	private TextureRect _employeeTexture;
	// Hidden unless WaitForContinue is called.
	[Export]
	private MenuOptionLabel _continueLabel;

	// Whether the continue button is showing and hasn't been pressed yet.
	private bool _waitingForContinue = false;

	public void SetWinner(EmployeeData winner)
	{
		_continueLabel.Visible = false;
		_winnerCircle.Modulate = winner.EmpColor.PrimaryColor;
		_employeeTexture.Texture = winner.EmployeeTexture;
		ShaderMaterial shaderMat = _employeeTexture.Material as ShaderMaterial;
		shaderMat.SetShaderParameter("primary", winner.EmpColor.PrimaryColor);
		shaderMat.SetShaderParameter("secondary", winner.EmpColor.SecondaryColor);
		shaderMat.SetShaderParameter("tertiary", winner.EmpColor.TertiaryColor);
	}

	// Shows the continue button until any player presses it.
	public async Task WaitForContinue()
	{
		OTMLogger.Instance.Info(this, "Waiting for players to continue.");
		_continueLabel.Visible = true;
		_waitingForContinue = true;
		await ToSignal(this, SignalName.ContinuePressed);
	}

	private void Continue()
	{
		if (_waitingForContinue == false)
		{
			return;
		}

		OTMLogger.Instance.Info(this, "Continue pressed.");
		_waitingForContinue = false;
		OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.CustomizationSelect);
		EmitSignal(SignalName.ContinuePressed);
	}

	private void OnContinueGuiInput(InputEvent @event)
	{
		if (@event is InputEventMouseButton mouseEvent && mouseEvent.ButtonIndex == MouseButton.Left && mouseEvent.Pressed)
		{
			_continueLabel.AcceptEvent();
			Continue();
		}
	}

	public override void _Ready()
	{
		base._Ready();

		// It's the only option, so it's always highlighted.
		_continueLabel.SetHighlighted(true, instant: true);
		_continueLabel.Visible = false;
		_continueLabel.GuiInput += OnContinueGuiInput;
	}

	public override void _Input(InputEvent @event)
	{
		base._Input(@event);

		// Only accept initial presses (no releases or holds). Mouse input is handled by the button.
		if (_waitingForContinue == false || @event.IsPressed() == false || @event.IsEcho())
		{
			return;
		}

		Settings.InputAction action = Settings.InputAction.NONE;
		if (@event is InputEventKey keyEvent)
		{
			action = OTMSaveData.Instance.Settings.GetActionFromKey(keyEvent.Keycode);
		}
		else if (@event is InputEventJoypadButton buttonEvent)
		{
			action = OTMSaveData.Instance.Settings.GetActionFromButton(buttonEvent.ButtonIndex);
		}

		if (action == Settings.InputAction.JUMP || action == Settings.InputAction.CONFIRM)
		{
			GetViewport().SetInputAsHandled();
			Continue();
		}
	}
}
