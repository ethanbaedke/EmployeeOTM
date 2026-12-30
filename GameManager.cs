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
		await _matchManager.FadeToBlack();
		_attract.HideAttract();

		// Wait for lobby to start.
		Lobby lobby = _lobbyScene.Instantiate<Lobby>();
		this.AddChild(lobby);
		await _matchManager.FadeFromBlack();
		Variant[] returnValues = await ToSignal(lobby, "PlayersReady");
		Array<EmployeeData> employeeData = returnValues[0].As<Array<EmployeeData>>();
		await _matchManager.FadeToBlack();
		lobby.QueueFree();
		await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

		// Play match.
		await _matchManager.StartMatchLoop(FillWithAIEmployees(employeeData));

		// Return to the attract screen. The match ends with the screen black,
		// and the music starts over from the lobby loop like it does between tournament matches.
		OtmAudioManager.Instance.RestartLobbyMusic();
		_attract.ShowAttract();
		await _matchManager.FadeFromBlack();
	}

	private async Task PlayTournament()
	{
		TournamentData tournamentData = await ChooseTournament();
		if (tournamentData == null)
		{
			await _attract.CloseMenu();
			return;
		}

		// Leave the attract screen. The main menu is put back now, ready for when the tournament is over.
		await _matchManager.FadeToBlack();
		_attract.HideAttract();
		await _attract.CloseMenu(instant: true);

		await PlayTournamentMatches(tournamentData);
		tournamentData.FreePlayers();

		// Return to the main menu.
		_attract.ShowAttract();
		await _matchManager.FadeFromBlack();
	}

	// Goes through the tournament menus in the attract screen's window until the players pick a tournament to play.
	// Returns null if they left instead. The last menu is still open when this returns.
	private async Task<TournamentData> ChooseTournament()
	{
		while (true)
		{
			// Made again each time, so it knows about any new or deleted saves.
			TournamentEntryPoint entryPoint = _tournamentEntryPointScene.Instantiate<TournamentEntryPoint>();
			await _attract.OpenMenu(entryPoint, "Tournament");
			TournamentEntryPoint.EntryOption option = await entryPoint.GetSelection();
			if (option == TournamentEntryPoint.EntryOption.Exit)
			{
				return null;
			}

			TournamentData tournamentData = option == TournamentEntryPoint.EntryOption.NewTournament ? await SetUpTournament() : await LoadTournament();
			if (tournamentData != null)
			{
				return tournamentData;
			}
		}
	}

	// Lets the players build a new tournament, and saves it once they start it.
	// Returns null if they went back instead.
	private async Task<TournamentData> SetUpTournament()
	{
		TournamentSetup tournamentSetup = _tournamentSetupScene.Instantiate<TournamentSetup>();
		await _attract.OpenMenu(tournamentSetup, "New Tournament");
		if (await tournamentSetup.WaitUntilFinished() == false)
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
	private async Task<TournamentData> LoadTournament()
	{
		TournamentLoad tournamentLoad = _tournamentLoadScene.Instantiate<TournamentLoad>();
		await _attract.OpenMenu(tournamentLoad, "Saved Tournaments");
		if (await tournamentLoad.WaitUntilFinished() == false)
		{
			return null;
		}

		return OTMSaveData.Instance.LoadTournament(tournamentLoad.ChosenSave);
	}

	// Goes back and forth between the bracket and its matches until the players leave, or the final match is won.
	// The screen must be black when this is called, and still is when it returns.
	private async Task PlayTournamentMatches(TournamentData data)
	{
		bool matchPlayed = false;
		while (true)
		{
			// Show the bracket.
			Tournament tournament = _tournamentScene.Instantiate<Tournament>();
			this.AddChild(tournament);
			tournament.InitializeTournament(data, matchPlayed, _matchManager.FadeToBlack, _matchManager.FadeFromBlack);
			// The first frame it draws is slow, since all of its text is prepared then. Keep that behind the black screen.
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
			SignalAwaiter tournamentFinished = ToSignal(tournament, Tournament.SignalName.TournamentFinished);
			await _matchManager.FadeFromBlack();
			tournament.StartShowingResults();
			Variant[] returnValues = await tournamentFinished;
			bool startMatch = returnValues[0].AsBool();
			await _matchManager.FadeToBlack();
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
	// The screen must be black when this is called, and still is when it returns.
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
		await _matchManager.FadeFromBlack();
		await playersReady;
		await _matchManager.FadeToBlack();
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
