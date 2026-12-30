using Godot;
using System;
using Godot.Collections;
using System.Linq;

public partial class MatchData : Node
{
    public enum MatchModifier
    {
        NONE,
        KNOCKBACK_UP,
        KNOCKBACK_DOWN,
        HIGH_FIVE,
        BOOST_PACK,
        DOUBLE_JUMP,
        
    }

    public EmployeeData[] Employees;
    public Dictionary<MatchModifier, int> Modifiers = new Dictionary<MatchModifier, int>();

    // What to call an employee on score screens. Tournament players and AI go by their tournament names.
    // Nobody has a name in a single game, so they go by their place in the match.
    public string GetScoreName(int employeeIndex)
    {
        EmployeeData employee = Employees[employeeIndex];
        bool named = employee.PlayerName.Length > 0 || employee.AIName.Length > 0;
        return named ? employee.DisplayName : $"Player {employeeIndex + 1}";
    }

    // Returns everyone from first to last place.
    // Players with the same total are ordered by who did better in the last mini-game, then by their order in the match.
    public EmployeeData[] GetPlacement()
    {
        return Employees.OrderByDescending(p => p.TotalPoints).ThenByDescending(p => p.PointsToAwardFromLastMiniGame).ToArray();
    }
}
