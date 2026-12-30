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

    // The side profile of each skin, facing right. Ordered to match EmployeeTextures.
    private static CompressedTexture2D[] _employeeSideTextures =
    {
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Finance-S-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Hair1-S-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Hair2-S-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Janitor-S-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Sweater-S-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/Tie-S-RGB.png"),
        GD.Load<CompressedTexture2D>("res://entities/scientist/skins/WFH-S-RGB.png"),
    };

    // The side profile of the skin with the given front texture, or null if there isn't one.
    public static CompressedTexture2D GetSideTexture(CompressedTexture2D frontTexture)
    {
        int index = System.Array.IndexOf(EmployeeTextures, frontTexture);
        return index == -1 ? null : _employeeSideTextures[index];
    }

	[Export] private MatchManager _matchManager;
	[Export] private Attract _attract;
	[Export] private PackedScene _lobbyScene;
	[Export] private PackedScene _tournamentEntryPointScene;
	[Export] private PackedScene _tournamentSetupScene;
	[Export] private PackedScene _tournamentLoadScene;
	[Export] private PackedScene _tournamentScene;
	[Export] private PackedScene _tournamentLobbyScene;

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

		// Return to the attract screen. The match ends with the black panel covering the screen,
		// and the music starts over from the lobby loop like it does between tournament matches.
		OtmAudioManager.Instance.RestartLobbyMusic();
		_attract.ShowAttract();
		await _matchManager.BlackPanelOutExternal();
	}

	private async Task PlayTournament()
	{
		// Leave the attract screen.
		await _matchManager.BlackPanelInExternal();
		_attract.HideAttract();

		// Stay in the tournament menus until the players pick a tournament to play or leave.
		TournamentData tournamentData = null;
		while (tournamentData == null)
		{
			TournamentEntryPoint entryPoint = _tournamentEntryPointScene.Instantiate<TournamentEntryPoint>();
			Variant[] entryValues = await ShowMenuScene(entryPoint, TournamentEntryPoint.SignalName.EntryFinished);
			TournamentEntryPoint.EntryOption option = (TournamentEntryPoint.EntryOption)entryValues[0].AsInt32();

			if (option == TournamentEntryPoint.EntryOption.Exit)
			{
				break;
			}
			else if (option == TournamentEntryPoint.EntryOption.NewTournament)
			{
				tournamentData = await SetUpTournament();
			}
			else
			{
				tournamentData = await LoadTournament();
			}
		}

		if (tournamentData != null)
		{
			await PlayTournamentMatches(tournamentData);
			tournamentData.FreePlayers();
		}

		// Return to the attract screen.
		_attract.ShowAttract();
		await _matchManager.BlackPanelOutExternal();
	}

	// Lets the players build a new tournament, and saves it once they start it.
	// Returns null if they went back instead.
	// The black panel must be covering the screen when this is called, and still is when it returns.
	private async Task<TournamentData> SetUpTournament()
	{
		TournamentSetup tournamentSetup = _tournamentSetupScene.Instantiate<TournamentSetup>();
		Variant[] returnValues = await ShowMenuScene(tournamentSetup, TournamentSetup.SignalName.SetupFinished);
		if (returnValues[0].AsBool() == false)
		{
			return null;
		}

		// The tournament takes over the players' data from setup.
		TournamentData tournamentData = new TournamentData(tournamentSetup.GetPlayers());
		OTMSaveData.Instance.SaveTournament(tournamentData);
		return tournamentData;
	}

	// Lets the players choose a saved tournament to continue.
	// Returns null if they went back instead, or the save couldn't be loaded.
	// The black panel must be covering the screen when this is called, and still is when it returns.
	private async Task<TournamentData> LoadTournament()
	{
		TournamentLoad tournamentLoad = _tournamentLoadScene.Instantiate<TournamentLoad>();
		Variant[] returnValues = await ShowMenuScene(tournamentLoad, TournamentLoad.SignalName.LoadFinished);
		if (returnValues[0].AsBool() == false)
		{
			return null;
		}

		return OTMSaveData.Instance.LoadTournament(tournamentLoad.ChosenSave);
	}

	// Shows a menu until it emits the given signal, then returns the signal's values.
	// The scene is freed afterward, but can still be read from until the end of the frame.
	// The black panel must be covering the screen when this is called, and still is when it returns.
	private async Task<Variant[]> ShowMenuScene(Node scene, StringName finishedSignal)
	{
		this.AddChild(scene);
		// Start listening before the black panel is gone, since input is already accepted while it's leaving.
		SignalAwaiter finished = ToSignal(scene, finishedSignal);
		await _matchManager.BlackPanelOutExternal();
		Variant[] returnValues = await finished;
		await _matchManager.BlackPanelInExternal();
		scene.QueueFree();
		return returnValues;
	}

	// Goes back and forth between the bracket and its matches until the players leave, or the final match is won.
	// The black panel must be covering the screen when this is called, and still is when it returns.
	private async Task PlayTournamentMatches(TournamentData data)
	{
		bool matchPlayed = false;
		while (true)
		{
			// Show the bracket.
			Tournament tournament = _tournamentScene.Instantiate<Tournament>();
			this.AddChild(tournament);
			tournament.InitializeTournament(data, matchPlayed);
			SignalAwaiter tournamentFinished = ToSignal(tournament, Tournament.SignalName.TournamentFinished);
			await _matchManager.BlackPanelOutExternal();
			tournament.StartShowingResults();
			Variant[] returnValues = await tournamentFinished;
			bool startMatch = returnValues[0].AsBool();
			await _matchManager.BlackPanelInExternal();
			tournament.QueueFree();
			await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

			if (startMatch == false)
			{
				break;
			}

			// Play the next match.
			EmployeeData[] players = data.GetNextMatchPlayers();
			await AssignInputDevices(players);
			bool isFinalMatch = data.GetMatchBracket(data.NextMatchIndex) == BracketType.Final;
			// Saved before the winners are shown, so leaving from that screen doesn't lose the result.
			await _matchManager.StartMatchLoop(players, data.GetNextMatchWinnerCount(), placement =>
			{
				data.FinishNextMatch(placement);
				OTMSaveData.Instance.SaveTournament(data);
			}, waitForContinue: isFinalMatch);
			matchPlayed = true;

			// The next match starts from the lobby again.
			OtmAudioManager.Instance.RestartLobbyMusic();

			// The winner has already been shown, so there's nothing left to see in the bracket.
			if (isFinalMatch)
			{
				break;
			}
		}
	}

	// Lets players choose who they are in a match. Everyone else is controlled by AI.
	// There must be at least one real player in the match.
	// The black panel must be covering the screen when this is called, and still is when it returns.
	private async Task AssignInputDevices(EmployeeData[] players)
	{
		// Anyone could have controlled these employees in an earlier match.
		foreach (EmployeeData player in players)
		{
			player.inputDevice = -2;
		}

		TournamentLobby lobby = _tournamentLobbyScene.Instantiate<TournamentLobby>();
		this.AddChild(lobby);
		lobby.InitializeLobby(players);
		SignalAwaiter playersReady = ToSignal(lobby, TournamentLobby.SignalName.PlayersReady);
		await _matchManager.BlackPanelOutExternal();
		await playersReady;
		await _matchManager.BlackPanelInExternal();
		lobby.QueueFree();
		await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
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
