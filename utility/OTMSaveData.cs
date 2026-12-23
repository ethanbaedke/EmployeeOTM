using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

public partial class OTMSaveData : Node
{
    public static OTMSaveData Instance { get; private set; } = null;

    [Export] public Settings Settings = null;

    private void LoadSettings()
    {
        if (ResourceLoader.Exists("user://settings.res"))
        {
            this.Settings = ResourceLoader.Load<Settings>("user://settings.res");
        }

        if (this.Settings != null)
        {
            OTMLogger.Instance.Info(this, "Settings successfully loaded from disk.");
        }
        else
        {
            this.Settings = new Settings();
            OTMLogger.Instance.Warn(this, "Settings failed to load from disk. Creating new default settings.");
        }
    }

    // Each tournament is saved to its own file in here, named by its save id.
    private const string TOURNAMENT_SAVE_DIRECTORY = "user://tournaments";
    private static readonly JsonSerializerOptions JSON_OPTIONS = new JsonSerializerOptions { WriteIndented = true };

    // Writes the tournament as it is now, replacing its last save.
    // Should be called whenever the tournament starts or a match in it finishes.
    public void SaveTournament(TournamentData tournament)
    {
        try
        {
            string directory = ProjectSettings.GlobalizePath(TOURNAMENT_SAVE_DIRECTORY);
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, tournament.SaveId + ".json");
            // Write next to the save first, so a crash partway through can't leave it half written.
            string tempPath = path + ".tmp";
            File.WriteAllText(tempPath, JsonSerializer.Serialize(tournament.ToSave(), JSON_OPTIONS));
            File.Move(tempPath, path, true);
            OTMLogger.Instance.Info(this, $"Tournament {tournament.SaveId} saved at match {tournament.NextMatchIndex + 1} of {tournament.MatchCount}.");
        }
        catch (Exception exception)
        {
            OTMLogger.Instance.Error(this, $"Failed to save tournament {tournament.SaveId}: {exception.Message}");
        }
    }

    // Every tournament save that can be read, most recently played first.
    public List<TournamentSave> GetTournamentSaves()
    {
        List<TournamentSave> saves = new List<TournamentSave>();
        string directory = ProjectSettings.GlobalizePath(TOURNAMENT_SAVE_DIRECTORY);
        if (Directory.Exists(directory) == false)
        {
            return saves;
        }

        foreach (string path in Directory.GetFiles(directory, "*.json"))
        {
            try
            {
                TournamentSave save = JsonSerializer.Deserialize<TournamentSave>(File.ReadAllText(path));
                if (save == null || save.Version != TournamentSave.CURRENT_VERSION)
                {
                    OTMLogger.Instance.Warn(this, $"Skipping tournament save {path}, since it's empty or from an unsupported version.");
                    continue;
                }
                // The file name is what gets overwritten on the next save.
                save.Id = Path.GetFileNameWithoutExtension(path);
                saves.Add(save);
            }
            catch (Exception exception)
            {
                OTMLogger.Instance.Warn(this, $"Skipping tournament save {path}, since it couldn't be read: {exception.Message}");
            }
        }

        saves.Sort((a, b) => b.SavedAt.CompareTo(a.SavedAt));
        return saves;
    }

    public bool HasTournamentSaves()
    {
        return GetTournamentSaves().Count > 0;
    }

    // Removes the tournament's save for good. Returns false if it couldn't be deleted.
    public bool DeleteTournament(TournamentSave save)
    {
        try
        {
            string path = Path.Combine(ProjectSettings.GlobalizePath(TOURNAMENT_SAVE_DIRECTORY), save.Id + ".json");
            File.Delete(path);
            OTMLogger.Instance.Info(this, $"Tournament {save.Id} deleted.");
            return true;
        }
        catch (Exception exception)
        {
            OTMLogger.Instance.Error(this, $"Failed to delete tournament {save.Id}: {exception.Message}");
            return false;
        }
    }

    // Rebuilds the saved tournament. Returns null if the save doesn't fit the current tournament layout.
    public TournamentData LoadTournament(TournamentSave save)
    {
        try
        {
            TournamentData tournament = TournamentData.FromSave(save);
            OTMLogger.Instance.Info(this, $"Tournament {save.Id} loaded at match {tournament.NextMatchIndex + 1} of {tournament.MatchCount}.");
            return tournament;
        }
        catch (Exception exception)
        {
            OTMLogger.Instance.Error(this, $"Failed to load tournament {save.Id}: {exception.Message}");
            return null;
        }
    }

    public override void _Ready()
    {
        base._Ready();
        Instance = this;

        LoadSettings();
    }
}
