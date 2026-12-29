using Godot;
using System;

// Shown after a tournament match that two players win, such as any match before the final.
// Each winner bounces in front of a circle of their colour, with their name above it.
public partial class DoubleWinnerDisplay : Control
{
	// Left winner first, then right.
	[Export]
	private TextureRect[] _winnerCircles = new TextureRect[2];
	[Export]
	private TextureRect[] _employeeTextures = new TextureRect[2];
	[Export]
	private Label[] _nameLabels = new Label[2];

	public void SetWinners(EmployeeData first, EmployeeData second)
	{
		SetWinner(0, first);
		SetWinner(1, second);
	}

	private void SetWinner(int side, EmployeeData winner)
	{
		_winnerCircles[side].Modulate = winner.EmpColor.PrimaryColor;
		_nameLabels[side].Text = winner.DisplayName;
		winner.EmpColor.StyleName(_nameLabels[side]);
		_employeeTextures[side].Texture = winner.EmployeeTexture;
		ShaderMaterial shaderMat = _employeeTextures[side].Material as ShaderMaterial;
		shaderMat.SetShaderParameter("primary", winner.EmpColor.PrimaryColor);
		shaderMat.SetShaderParameter("secondary", winner.EmpColor.SecondaryColor);
		shaderMat.SetShaderParameter("tertiary", winner.EmpColor.TertiaryColor);
	}
}
