using Godot;
using System;
using System.Threading.Tasks;
using Godot.Collections;
using System.Linq;
using System.Text.RegularExpressions;
using FmodGodot;
using FMOD.Studio;
using FMOD;
using System.Runtime.InteropServices;

public partial class GameManager : Node2D
{
	public static EmployeeColor[] EmployeeColors =
	{
		GD.Load<EmployeeColor>("res://employee_colors/employee_color_0.tres"),
		GD.Load<EmployeeColor>("res://employee_colors/employee_color_1.tres"),
        GD.Load<EmployeeColor>("res://employee_colors/employee_color_2.tres"),
        GD.Load<EmployeeColor>("res://employee_colors/employee_color_3.tres"),
        GD.Load<EmployeeColor>("res://employee_colors/employee_color_4.tres"),
        GD.Load<EmployeeColor>("res://employee_colors/employee_color_5.tres"),
        GD.Load<EmployeeColor>("res://employee_colors/employee_color_6.tres"),
	};

    public static CompressedTexture2D[] EmployeeTextures =
    {
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Finance-F-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Hair1-F-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Hair2-F-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Janitor-F-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Sweater-F-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Tie-F-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/WFH-F-RGB.png"),
    };

	[Export] private MatchManager _matchManager;
	[Export] private Attract _attract;
	[Export] private PackedScene _lobbyScene;
	[Export] private PackedScene _tournamentSetupScene;

	private async void GameLoop()
	{
		OTMLogger.Instance.Info(this, "Starting game loop.");

		while (true)
		{
			Attract.MenuOption option = await _attract.GetMenuSelection();
			switch (option)
			{
				case Attract.MenuOption.SingleGame:
					await PlaySingleGame();
					break;
				case Attract.MenuOption.Tournament:
					await PlayTournament();
					break;
				case Attract.MenuOption.Settings:
					OTMLogger.Instance.Warn(this, "Settings is not implemented yet.");
					break;
				case Attract.MenuOption.Quit:
					OTMLogger.Instance.Info(this, "Quitting game.");
					GetTree().Quit();
					return;
			}
		}
	}

	private async Task PlaySingleGame()
	{
		// Leave the attract screen.
		await _matchManager.BlackPanelInExternal();
		_attract.HideAttract();

		// Wait for lobby to start.
		Lobby lobby = _lobbyScene.Instantiate<Lobby>();
		this.AddChild(lobby);
		await _matchManager.BlackPanelOutExternal();
		Variant[] returnValues = await ToSignal(lobby, "PlayersReady");
		Array<EmployeeData> employeeData = returnValues[0].As<Array<EmployeeData>>();
		await _matchManager.BlackPanelInExternal();
		lobby.QueueFree();
		await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

		// Play match.
		await _matchManager.StartMatchLoop(FillWithAIEmployees(employeeData));
	}

	private async Task PlayTournament()
	{
		// Leave the attract screen.
		await _matchManager.BlackPanelInExternal();
		_attract.HideAttract();

		// Stay in setup until the players leave.
		TournamentSetup tournamentSetup = _tournamentSetupScene.Instantiate<TournamentSetup>();
		this.AddChild(tournamentSetup);
		await _matchManager.BlackPanelOutExternal();
		await ToSignal(tournamentSetup, TournamentSetup.SignalName.TournamentExited);

		// Return to the attract screen.
		await _matchManager.BlackPanelInExternal();
		tournamentSetup.QueueFree();
		_attract.ShowAttract();
		await _matchManager.BlackPanelOutExternal();
	}

	// Returns the given employees plus AI employees, up to 4 total, with unused textures and colors.
	public static EmployeeData[] FillWithAIEmployees(Array<EmployeeData> employeeData)
	{
		// C# lists, not Godot arrays: picking from a Godot array round-trips the static resources through Variants,
		// which leaves them referenced at exit.
		System.Collections.Generic.List<EmployeeData> filledEmployeeData = new System.Collections.Generic.List<EmployeeData>(employeeData);
		System.Collections.Generic.List<CompressedTexture2D> unusedTextures = new System.Collections.Generic.List<CompressedTexture2D>(EmployeeTextures);
		System.Collections.Generic.List<EmployeeColor> unusedColors = new System.Collections.Generic.List<EmployeeColor>(EmployeeColors);
		foreach (EmployeeData data in filledEmployeeData)
		{
			unusedTextures.Remove(data.EmployeeTexture);
			unusedColors.Remove(data.EmpColor);
		}
		for (int i = filledEmployeeData.Count; i < 4; i++)
		{
			CompressedTexture2D aiTexture = unusedTextures[GD.RandRange(0, unusedTextures.Count - 1)];
			unusedTextures.Remove(aiTexture);
			EmployeeColor aiColor = unusedColors[GD.RandRange(0, unusedColors.Count - 1)];
			unusedColors.Remove(aiColor);
			EmployeeData aiData = new EmployeeData();
			aiData.EmployeeTexture = aiTexture;
			aiData.EmpColor = aiColor;
			filledEmployeeData.Add(aiData);
		}
		return filledEmployeeData.ToArray();
	}

	public override void _Ready()
	{
		base._Ready();

		GameLoop();
	}
}
