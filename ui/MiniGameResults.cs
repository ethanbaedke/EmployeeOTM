using Godot;
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot.Collections;

public partial class MiniGameResults : Control
{
    [Export] private Panel[] _employeeStands;
    [Export] private TextureRect[] _employeeTextures;

    private const float MINIMUM_HEIGHT = 176.0f;
    private const float MAXIUMUM_HEIGHT = 776.0f;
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

            // Reset employee and stand height.
            _employeeTextures[i].Position = new Vector2(_employeeTextures[i].Position.X, 914.0f);
            _employeeStands[i].Size = new Vector2(96.0f, 26.0f);
            _employeeStands[i].Position = new Vector2(_employeeStands[i].Position.X, 1054.0f);
        }
    }

    public async Task PlayResultsAnimation()
    {
        await ToSignal(GetTree().CreateTimer(1.0f), SceneTreeTimer.SignalName.Timeout);

        if (_employeeData == null || _employeeData.Count != 4)
        {
            OTMLogger.Instance.Error(this, "Winner paper must be initialized with employee data of size 4 before winner animation is played.");
            return;
        }

        int minPoints = int.MaxValue;
        int maxPoints = 0;
        foreach (EmployeeData empData in _employeeData)
        {
            minPoints = Mathf.Min(minPoints, empData.MiniGamePointTracker);
            maxPoints = Mathf.Max(maxPoints, empData.MiniGamePointTracker);
        }

        EmployeeData[] orderedEmployees = _employeeData.OrderByDescending(p => p.MiniGamePointTracker).ToArray();
        for (int i = 3; i >= 0; i--)
        {
            _ = RaiseEmployee(_employeeData.IndexOf(orderedEmployees[i]), Mathf.InverseLerp(minPoints, maxPoints, orderedEmployees[i].MiniGamePointTracker));
            await ToSignal(GetTree().CreateTimer(EMPLOYEE_RAISE_SEPERATION_TIME), SceneTreeTimer.SignalName.Timeout);
        }

        await ToSignal(GetTree().CreateTimer(EMPLOYEE_RAISE_TIME + 2.0f), SceneTreeTimer.SignalName.Timeout);
    }

    // Place is 1-4 (1st-4th).
    private async Task RaiseEmployee(int index, float percent)
    {
        if (percent < 0.0f || percent > 1.0f)
        {
            OTMLogger.Instance.Error(this, "Raise employee must be called with a place in the range 1-4 (1st-4th).");
        }
        if (index < 0 || index > 3)
        {
            OTMLogger.Instance.Error(this, "Raise employee must be called with an index in the range 0-3.");
        }

        TextureRect employeeTexture = _employeeTextures[index];
        Panel employeeStand = _employeeStands[index];
        float height = Mathf.Lerp(MINIMUM_HEIGHT, MAXIUMUM_HEIGHT, percent);

        OTMLogger.Instance.Info(this, "Percent: " + percent.ToString() + " - Height: " + height.ToString());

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
