using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot.Collections;

public partial class MiniGameResults : Control
{
	[Export] private Panel[] _employeeStands;
	[Export] private TextureRect[] _employeeTextures;
	// Each sits above its employee's head, and moves with them.
	[Export] private Label[] _nameLabels;

	private const float MINIMUM_HEIGHT = 176.0f;
	private const float MAXIUMUM_HEIGHT = 720.0f;
	// Players with different scores are at least this far apart in height, however close their scores are.
	private const float MINIMUM_HEIGHT_DIFFERENCE = 40.0f;
	// Employees stand 400 apart.
	private const float MAXIMUM_NAME_WIDTH = 370.0f;
	private const float EMPLOYEE_RAISE_SEPERATION_TIME = 0.25f;
	private const float EMPLOYEE_RAISE_TIME = 1.0f;
	private const Tween.EaseType EMPLOYEE_RAISE_EASE_TYPE = Tween.EaseType.Out;
	private const Tween.TransitionType EMPLOYEE_RAISE_TRANSITION_TYPE = Tween.TransitionType.Spring;

	private Array<EmployeeData> _employeeData;

	public void InitializeMiniGameResults(MatchData matchData)
	{
		_employeeData = new Array<EmployeeData>(matchData.Employees);

		for (int i = 0; i < 4; i++)
		{
			// Set color of employee stand.
			StyleBoxFlat sb = _employeeStands[i].GetThemeStylebox("panel") as StyleBoxFlat;
			StyleBoxFlat customSB = sb.Duplicate() as StyleBoxFlat;
			customSB.BgColor = matchData.Employees[i].EmpColor.PrimaryColor;
			_employeeStands[i].AddThemeStyleboxOverride("panel", customSB);

			// Set outline color of employee.
			ShaderMaterial shaderMat = _employeeTextures[i].Material as ShaderMaterial;
			shaderMat.SetShaderParameter("primary", matchData.Employees[i].EmpColor.PrimaryColor);
			shaderMat.SetShaderParameter("secondary", matchData.Employees[i].EmpColor.SecondaryColor);
			shaderMat.SetShaderParameter("tertiary", matchData.Employees[i].EmpColor.TertiaryColor);

			// Set employee texture.
			_employeeTextures[i].Texture = matchData.Employees[i].EmployeeTexture;

			// Set name.
			_nameLabels[i].Text = matchData.GetScoreName(i);
			matchData.Employees[i].EmpColor.StyleName(_nameLabels[i]);
			_nameLabels[i].FitTextToWidth(MAXIMUM_NAME_WIDTH);

			// Reset employee and stand height.
			_employeeTextures[i].Position = new Vector2(_employeeTextures[i].Position.X, 914.0f);
			_employeeStands[i].Size = new Vector2(96.0f, 26.0f);
			_employeeStands[i].Position = new Vector2(_employeeStands[i].Position.X, 1054.0f);
		}
	}

	public async Task PlayResultsAnimation()
	{
		await this.WaitSeconds(1.0f);

		if (_employeeData == null || _employeeData.Count != 4)
		{
			OTMLogger.Instance.Error(this, "Winner paper must be initialized with employee data of size 4 before winner animation is played.");
			return;
		}

		int[] sortedScores = _employeeData.Select(p => p.LastMiniGameScore).OrderByDescending(score => score).ToArray();
		float[] heights = GetHeights(sortedScores);
		// Raise everyone from left to right.
		for (int i = 0; i < 4; i++)
		{
			// Tied players find the same score, which is fine since they have the same height.
			_ = RaiseEmployee(i, heights[System.Array.IndexOf(sortedScores, _employeeData[i].LastMiniGameScore)]);
			await this.WaitSeconds(EMPLOYEE_RAISE_SEPERATION_TIME);
		}

		await this.WaitSeconds(EMPLOYEE_RAISE_TIME + 2.0f);
	}

	// How high to raise each player, given their scores from highest to lowest. The best score gets the maximum height
	// and the worst gets the minimum, with the others in between according to their scores.
	// Equal scores always get equal heights, and different ones are at least MINIMUM_HEIGHT_DIFFERENCE apart.
	private static float[] GetHeights(int[] scores)
	{
		int last = scores.Length - 1;
		float[] heights = new float[scores.Length];

		// From the top down, push anyone too close to the player above them lower.
		// When everyone ties, they all get the maximum height.
		heights[0] = MAXIUMUM_HEIGHT;
		for (int i = 1; i <= last; i++)
		{
			if (scores[i] == scores[i - 1])
			{
				heights[i] = heights[i - 1];
				continue;
			}
			float height = Mathf.Remap(scores[i], scores[last], scores[0], MINIMUM_HEIGHT, MAXIUMUM_HEIGHT);
			heights[i] = Mathf.Min(height, heights[i - 1] - MINIMUM_HEIGHT_DIFFERENCE);
		}

		// That can push players near the bottom too low, so do the same from the bottom up.
		heights[last] = Mathf.Max(heights[last], MINIMUM_HEIGHT);
		for (int i = last - 1; i >= 0; i--)
		{
			heights[i] = scores[i] == scores[i + 1]
				? heights[i + 1]
				: Mathf.Max(heights[i], heights[i + 1] + MINIMUM_HEIGHT_DIFFERENCE);
		}
		return heights;
	}

	private async Task RaiseEmployee(int index, float height)
	{
		if (height < MINIMUM_HEIGHT || height > MAXIUMUM_HEIGHT)
		{
			OTMLogger.Instance.Error(this, $"Raise employee must be called with a height in the range {MINIMUM_HEIGHT}-{MAXIUMUM_HEIGHT}.");
		}
		if (index < 0 || index > 3)
		{
			OTMLogger.Instance.Error(this, "Raise employee must be called with an index in the range 0-3.");
		}

		TextureRect employeeTexture = _employeeTextures[index];
		Panel employeeStand = _employeeStands[index];

		OTMLogger.Instance.Info(this, "Height: " + height.ToString());

		// Employees rise from left to right, each sounding higher than the last.
		OtmAudioManager.Instance.PlaySoundEffect(OtmAudioManager.SoundEffect.Rise, pitchMultiplier: OtmAudioManager.GetRisingPitch(index));

		Tween employeePosTween = CreateTween();
		employeePosTween.TweenProperty(employeeTexture, "position", new Vector2(employeeTexture.Position.X, 1080.0f - height - 140.0f), EMPLOYEE_RAISE_TIME)
			.SetEase(EMPLOYEE_RAISE_EASE_TYPE)
			.SetTrans(EMPLOYEE_RAISE_TRANSITION_TYPE);
		Tween standSizeTween = CreateTween();
		standSizeTween.TweenProperty(employeeStand, "size", new Vector2(employeeStand.Size.X, height), EMPLOYEE_RAISE_TIME)
			.SetEase(EMPLOYEE_RAISE_EASE_TYPE)
			.SetTrans(EMPLOYEE_RAISE_TRANSITION_TYPE);
		Tween standPosTween = CreateTween();
		standPosTween.TweenProperty(employeeStand, "position", new Vector2(employeeStand.Position.X, 1080.0f - height), EMPLOYEE_RAISE_TIME)
			.SetEase(EMPLOYEE_RAISE_EASE_TYPE)
			.SetTrans(EMPLOYEE_RAISE_TRANSITION_TYPE);
	}
}
