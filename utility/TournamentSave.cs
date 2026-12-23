using System;
using System.Collections.Generic;
using System.Linq;

// A tournament as it's written to disk. Only taken between matches, so a match that was cut short is played again.
// Players are referred to by their position in Players.
public class TournamentSave
{
    // Bumped whenever the layout changes in a way older saves can't be read with.
    public const int CURRENT_VERSION = 1;

    public int Version { get; set; } = CURRENT_VERSION;
    // Also the save's file name.
    public string Id { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime SavedAt { get; set; }
    // Everyone in the tournament, including AI.
    public List<PlayerSave> Players { get; set; } = new List<PlayerSave>();
    // Every match in the order they're played.
    public List<MatchSave> Matches { get; set; } = new List<MatchSave>();
    public int NextMatchIndex { get; set; }

    public bool IsFinished => NextMatchIndex >= Matches.Count;

    // The names of the real players, in the order they joined.
    public IEnumerable<string> GetPlayerNames()
    {
        return Players.Where(player => player.PlayerName.Length > 0).Select(player => player.PlayerName);
    }
}

public class PlayerSave
{
    public string PlayerName { get; set; } = "";
    public string AIName { get; set; } = "";
    // Resource paths, so the order of GameManager's lists can change without breaking saves.
    public string Texture { get; set; } = "";
    public string Color { get; set; } = "";
}

public class MatchSave
{
    // Only for reading the file. The bracket layout is rebuilt in code when loading.
    public string Bracket { get; set; } = "";
    // From top to bottom. -1 for spots that aren't decided yet.
    public int[] Players { get; set; } = Array.Empty<int>();
    // From first to last place. Null until the match is finished.
    public int[] Placement { get; set; } = null;
}
