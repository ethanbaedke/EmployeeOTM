using Godot;
using System;
using System.Collections.Generic;

// Who is in a tournament, and where they are in the winners bracket.
public class TournamentData
{
    public const int PLAYER_COUNT = 32;
    public const int PLAYERS_PER_MATCH = 4;
    public const int ADVANCING_PER_MATCH = 2;
    public const int FIRST_ROUND_MATCH_COUNT = PLAYER_COUNT / PLAYERS_PER_MATCH;

    // Everyone in the tournament, including AI.
    public EmployeeData[] Players { get; private set; }
    // The players in each round, from all 32 down to the 2 who win the bracket. Null for spots that aren't decided yet.
    // Every 4 in a row play a match, and the 2 who move on from match N take spots N * 2 and N * 2 + 1 of the next round.
    public EmployeeData[][] WinnersRounds { get; private set; }

    // Counts through every match in the bracket in the order they're played, which is round by round.
    // Equal to the number of matches once the bracket is finished.
    public int NextMatchIndex { get; private set; } = 0;
    public bool IsWinnersBracketFinished => GetMatchRound(NextMatchIndex, out _) == WinnersRounds.Length - 1;

    // Adds AI to the given players until the tournament is full, then places everyone randomly in the first round.
    public TournamentData(IEnumerable<EmployeeData> players)
    {
        List<EmployeeData> filledPlayers = new List<EmployeeData>(players);
        FillWithAI(filledPlayers);
        Players = filledPlayers.ToArray();

        List<EmployeeData[]> rounds = new List<EmployeeData[]>();
        for (int count = PLAYER_COUNT; count >= ADVANCING_PER_MATCH; count = count / PLAYERS_PER_MATCH * ADVANCING_PER_MATCH)
        {
            rounds.Add(new EmployeeData[count]);
        }
        WinnersRounds = rounds.ToArray();

        Players.CopyTo(WinnersRounds[0], 0);
        // TODO: Temporarily disabled for testing, so the first matches have as many real players as possible.
        // Random.Shared.Shuffle(WinnersRounds[0]);
    }

    // Which match the winners of the given match play in next. Two matches in a row lead to the same one.
    // For the final match, this is one past the last match, which stands for the spots of the bracket's winners.
    public static int GetFollowingMatchIndex(int matchIndex)
    {
        return FIRST_ROUND_MATCH_COUNT + matchIndex / 2;
    }

    // The players in the given match, with null for any that aren't decided yet.
    // One past the last match gives the winners of the bracket.
    public EmployeeData[] GetMatchPlayers(int matchIndex)
    {
        int round = GetMatchRound(matchIndex, out int match);
        int count = Mathf.Min(PLAYERS_PER_MATCH, WinnersRounds[round].Length);
        return WinnersRounds[round].AsSpan(match * PLAYERS_PER_MATCH, count).ToArray();
    }

    // The players who moved on from the given match, which must be finished.
    public EmployeeData[] GetMatchWinners(int matchIndex)
    {
        int round = GetMatchRound(matchIndex, out int match);
        return WinnersRounds[round + 1].AsSpan(match * ADVANCING_PER_MATCH, ADVANCING_PER_MATCH).ToArray();
    }

    // The players in the next match. The bracket must not be finished.
    public EmployeeData[] GetNextMatchPlayers()
    {
        return GetMatchPlayers(NextMatchIndex);
    }

    // Moves the best players of the next match on to the following round. Expects players ordered from first to last place.
    public void FinishNextMatch(EmployeeData[] placement)
    {
        int round = GetMatchRound(NextMatchIndex, out int match);
        for (int i = 0; i < ADVANCING_PER_MATCH; i++)
        {
            WinnersRounds[round + 1][match * ADVANCING_PER_MATCH + i] = placement[i];
        }
        NextMatchIndex++;
    }

    // Whether the next match has no real players in it. The bracket must not be finished.
    public bool IsNextMatchAllAI()
    {
        return Array.TrueForAll(GetNextMatchPlayers(), player => player.PlayerName.Length == 0);
    }

    // Finishes the next match without playing it, with random winners.
    public void SkipNextMatch()
    {
        EmployeeData[] placement = GetNextMatchPlayers();
        Random.Shared.Shuffle(placement);
        FinishNextMatch(placement);
    }

    // Returns the round the given match is in, and which match of that round it is.
    // One past the last match gives the last round, which only holds the winners.
    private int GetMatchRound(int matchIndex, out int match)
    {
        int round = 0;
        match = matchIndex;
        while (round < WinnersRounds.Length - 1 && match >= WinnersRounds[round].Length / PLAYERS_PER_MATCH)
        {
            match -= WinnersRounds[round].Length / PLAYERS_PER_MATCH;
            round++;
        }
        return round;
    }

    // Employee data isn't in the tree, so it must be freed by hand once the tournament is over.
    public void FreePlayers()
    {
        foreach (EmployeeData player in Players)
        {
            player.Free();
        }
    }

    // Each AI gets a sprite and color combination that nobody else has, for as long as there are any left.
    private static void FillWithAI(List<EmployeeData> players)
    {
        List<(CompressedTexture2D Texture, EmployeeColor Color)> unusedLooks = GetAllLooks();
        foreach (EmployeeData player in players)
        {
            unusedLooks.Remove((player.EmployeeTexture, player.EmpColor));
        }

        while (players.Count < PLAYER_COUNT)
        {
            if (unusedLooks.Count == 0)
            {
                // Everything is taken, so start repeating.
                unusedLooks = GetAllLooks();
            }

            int lookIndex = GD.RandRange(0, unusedLooks.Count - 1);
            EmployeeData ai = new EmployeeData();
            ai.EmployeeTexture = unusedLooks[lookIndex].Texture;
            ai.EmpColor = unusedLooks[lookIndex].Color;
            unusedLooks.RemoveAt(lookIndex);
            players.Add(ai);
        }
    }

    private static List<(CompressedTexture2D Texture, EmployeeColor Color)> GetAllLooks()
    {
        List<(CompressedTexture2D Texture, EmployeeColor Color)> looks = new List<(CompressedTexture2D Texture, EmployeeColor Color)>();
        foreach (CompressedTexture2D texture in GameManager.EmployeeTextures)
        {
            foreach (EmployeeColor color in GameManager.EmployeeColors)
            {
                looks.Add((texture, color));
            }
        }
        return looks;
    }
}
