using Godot;
using System;

public partial class EmployeeData : GodotObject
{
    public EmployeeColor EmpColor;
    public CompressedTexture2D EmployeeTexture;
    // Entered by the player when joining a tournament. Empty otherwise.
    public string PlayerName = "";
    // Given to AI in a tournament. Kept apart from PlayerName, since an empty PlayerName is what marks an employee as AI.
    public string AIName = "";
    // What to call this employee in menus.
    public string DisplayName => PlayerName.Length > 0 ? PlayerName : AIName.Length > 0 ? $"{AIName} (AI)" : "AI";
    // The number of points this employee has accrued this match.
    public int TotalPoints = 0;
    // The number of points this employee should be awarded from the last mini-game.
    public int PointsToAwardFromLastMiniGame = 0;
    // Used to track points however they're awarded during a mini-game.
    // These points have no correlation to the above two point variables, and values set here could be wildley different between mini-games.
    public int MiniGamePointTracker = 0;
    // MiniGamePointTracker from the moment the last mini-game ended, which is what its stars are based on.
    // The mini-game keeps running until the screen is covered, so MiniGamePointTracker can still go up after that.
    public int LastMiniGameScore = 0;
    // -2 represents an AI controlled employee.
    public int inputDevice = -2;

    public EmployeeData()
    {
        int randColor = GD.RandRange(0, GameManager.EmployeeColors.Length - 1);
        EmpColor = GameManager.EmployeeColors[randColor];
        int randTexture = GD.RandRange(0, GameManager.EmployeeTextures.Length - 1);
        EmployeeTexture = GameManager.EmployeeTextures[randTexture];
    }
}
