using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Which part of a double elimination tournament a match is in.
public enum BracketType
{
    Winners,
    Losers,
    Final,
}

// Who is in a double elimination tournament, and where they are in it.
// Winners of a winners bracket match move on in the winners bracket, and its losers drop to the losers bracket.
// Losers of a losers bracket match are out. The winners of both brackets meet in the final match.
public class TournamentData
{
    public const int PLAYER_COUNT = 32;
    public const int PLAYERS_PER_MATCH = 4;
    public const int ADVANCING_PER_MATCH = 2;
    // Only first place wins the final match.
    public const int FINAL_WINNER_COUNT = 1;
    // Every match is split into a top and bottom half. Each half is filled by the players who moved on from one earlier match,
    // or by any two players who dropped out of one round of the winners bracket.
    public const int HALF_SIZE = PLAYERS_PER_MATCH / 2;
    public const int FIRST_ROUND_MATCH_COUNT = PLAYER_COUNT / PLAYERS_PER_MATCH;

    // How bad it is for two players to meet again when drawing the losers bracket, for each time they've already met.
    // Rematches between real players matter most, and ones between AI barely matter.
    private const int REAL_REMATCH_COST = 100;
    private const int MIXED_REMATCH_COST = 10;
    private const int AI_REMATCH_COST = 1;
    // How many random draws to improve on before keeping the best one.
    private const int DRAW_ATTEMPT_COUNT = 50;

    private class Match
    {
        public BracketType Bracket;
        // Its order in the tournament, which is the order matches are played in. -1 until it's scheduled.
        public int Index = -1;
        public EmployeeData[] Players = new EmployeeData[PLAYERS_PER_MATCH];
        // The matches that must be finished before the players in each half are decided. Empty for halves filled at the start of the tournament.
        // Either the one match whose winners fill the half, or the whole winners bracket round whose losers are drawn into it.
        public Match[][] Feeders = new Match[][] { Array.Empty<Match>(), Array.Empty<Match>() };
        // Whether each half is filled by players dropping from the winners bracket.
        public bool[] IsDropHalf = new bool[2];
        // The match and half that the winners go to next. Null for the final match.
        public Match WinnersMatch;
        public int WinnersHalf;
        // The losers bracket round that the losers are drawn into. Null if losing knocks them out.
        public List<Match> LosersRound;
        // Everyone in the match from first to last place. Null until it's finished.
        public EmployeeData[] Placement;

        public int WinnerCount => Bracket == BracketType.Final ? FINAL_WINNER_COUNT : ADVANCING_PER_MATCH;
    }

    // Everyone in the tournament, including AI.
    public EmployeeData[] Players { get; private set; }
    // Names the tournament's save file.
    public string SaveId { get; private set; }
    public DateTime CreatedAt { get; private set; }

    // Every match in the order they're played.
    private Match[] _matches;
    // The matches of each bracket ordered by round, then by match, from top to bottom.
    private Dictionary<BracketType, List<Match>> _bracketMatches = new Dictionary<BracketType, List<Match>>();

    public int MatchCount => _matches.Length;
    // Counts through every match in the order they're played. Equal to the number of matches once the tournament is finished.
    public int NextMatchIndex { get; private set; } = 0;
    public bool IsFinished => NextMatchIndex >= _matches.Length;

    // Adds AI to the given players until the tournament is full, then places everyone in the first round with the real players spread out.
    public TournamentData(IEnumerable<EmployeeData> players)
    {
        CreatedAt = DateTime.Now;
        // Includes milliseconds, so two tournaments can't end up with the same save.
        SaveId = CreatedAt.ToString("yyyyMMdd-HHmmss-fff");

        List<EmployeeData> filledPlayers = new List<EmployeeData>(players);
        FillWithAI(filledPlayers);
        Players = filledPlayers.ToArray();

        BuildMatches();

        SeedFirstRound();
    }

    // Only builds the bracket. Everything else is filled in by FromSave.
    private TournamentData()
    {
        BuildMatches();
    }

    // Everything needed to pick the tournament back up where it is now.
    public TournamentSave ToSave()
    {
        TournamentSave save = new TournamentSave
        {
            Id = SaveId,
            CreatedAt = CreatedAt,
            SavedAt = DateTime.Now,
            NextMatchIndex = NextMatchIndex,
        };

        foreach (EmployeeData player in Players)
        {
            save.Players.Add(new PlayerSave
            {
                PlayerName = player.PlayerName,
                AIName = player.AIName,
                Texture = player.EmployeeTexture.ResourcePath,
                Color = player.EmpColor.ResourcePath,
            });
        }

        foreach (Match match in _matches)
        {
            save.Matches.Add(new MatchSave
            {
                Bracket = match.Bracket.ToString(),
                Players = Array.ConvertAll(match.Players, player => player == null ? -1 : Array.IndexOf(Players, player)),
                Placement = match.Placement == null ? null : Array.ConvertAll(match.Placement, player => Array.IndexOf(Players, player)),
            });
        }

        return save;
    }

    // Rebuilds a tournament from a save. Throws if the save doesn't fit the current bracket layout.
    // The players are new objects, and must be freed with FreePlayers like any other tournament's.
    public static TournamentData FromSave(TournamentSave save)
    {
        TournamentData data = new TournamentData();
        if (save.Version != TournamentSave.CURRENT_VERSION)
        {
            throw new FormatException($"Unsupported save version {save.Version}.");
        }
        if (save.Players.Count != PLAYER_COUNT)
        {
            throw new FormatException($"Expected {PLAYER_COUNT} players, found {save.Players.Count}.");
        }
        if (save.Matches.Count != data._matches.Length)
        {
            throw new FormatException($"Expected {data._matches.Length} matches, found {save.Matches.Count}.");
        }
        if (save.NextMatchIndex < 0 || save.NextMatchIndex > save.Matches.Count)
        {
            throw new FormatException($"Next match {save.NextMatchIndex} is out of range.");
        }

        data.SaveId = save.Id;
        data.CreatedAt = save.CreatedAt;
        data.NextMatchIndex = save.NextMatchIndex;

        for (int i = 0; i < data._matches.Length; i++)
        {
            Match match = data._matches[i];
            MatchSave matchSave = save.Matches[i];
            if (matchSave.Bracket != match.Bracket.ToString())
            {
                throw new FormatException($"Match {i} should be in the {match.Bracket} bracket, not {matchSave.Bracket}.");
            }
            if (matchSave.Players == null || matchSave.Players.Length != PLAYERS_PER_MATCH)
            {
                throw new FormatException($"Match {i} doesn't have {PLAYERS_PER_MATCH} spots.");
            }
            if (matchSave.Placement != null && matchSave.Placement.Length != PLAYERS_PER_MATCH)
            {
                throw new FormatException($"Match {i} doesn't have {PLAYERS_PER_MATCH} places.");
            }
            if ((matchSave.Placement != null) != (i < save.NextMatchIndex))
            {
                throw new FormatException($"Match {i} doesn't agree with the next match on whether it's finished.");
            }
            ValidatePlayerIndices(matchSave.Players, true, i);
            if (matchSave.Placement != null)
            {
                ValidatePlayerIndices(matchSave.Placement, false, i);
            }
        }

        // Only create players once nothing else can go wrong, so they never need to be freed here.
        data.Players = new EmployeeData[save.Players.Count];
        for (int i = 0; i < save.Players.Count; i++)
        {
            PlayerSave playerSave = save.Players[i];
            EmployeeData player = new EmployeeData();
            player.PlayerName = playerSave.PlayerName ?? "";
            player.AIName = playerSave.AIName ?? "";
            // Anything that no longer exists keeps the random look the constructor gave it.
            CompressedTexture2D texture = Array.Find(GameManager.EmployeeTextures, candidate => candidate.ResourcePath == playerSave.Texture);
            if (texture != null)
            {
                player.EmployeeTexture = texture;
            }
            EmployeeColor color = Array.Find(GameManager.EmployeeColors, candidate => candidate.ResourcePath == playerSave.Color);
            if (color != null)
            {
                player.EmpColor = color;
            }
            data.Players[i] = player;
        }

        for (int i = 0; i < data._matches.Length; i++)
        {
            Match match = data._matches[i];
            MatchSave matchSave = save.Matches[i];
            match.Players = Array.ConvertAll(matchSave.Players, index => index < 0 ? null : data.Players[index]);
            match.Placement = matchSave.Placement == null ? null : Array.ConvertAll(matchSave.Placement, index => data.Players[index]);
        }

        return data;
    }

    // Spots must point at a player, unless they're allowed to be undecided (-1).
    private static void ValidatePlayerIndices(int[] indices, bool allowUndecided, int matchIndex)
    {
        foreach (int index in indices)
        {
            if (index >= PLAYER_COUNT || index < (allowUndecided ? -1 : 0))
            {
                throw new FormatException($"Match {matchIndex} has an invalid player {index}.");
            }
        }
    }

    // The bracket the given match is in.
    public BracketType GetMatchBracket(int matchIndex)
    {
        return _matches[matchIndex].Bracket;
    }

    // The indices of the matches in the given bracket, ordered by round, then by match from top to bottom.
    public int[] GetBracketMatches(BracketType bracket)
    {
        return _bracketMatches[bracket].ConvertAll(match => match.Index).ToArray();
    }

    // The match the winners of the given match play in next, and which half of it they fill. -1 for the final match.
    public int GetWinnersMatch(int matchIndex, out int half)
    {
        Match match = _matches[matchIndex];
        half = match.WinnersHalf;
        return match.WinnersMatch?.Index ?? -1;
    }

    // The players in the given match as of when only the given number of matches had been played.
    // Spots that weren't decided yet are null.
    public EmployeeData[] GetMatchPlayers(int matchIndex, int finishedMatchCount)
    {
        Match match = _matches[matchIndex];
        EmployeeData[] players = (EmployeeData[])match.Players.Clone();
        for (int half = 0; half < match.Feeders.Length; half++)
        {
            if (Array.Exists(match.Feeders[half], feeder => feeder.Index >= finishedMatchCount))
            {
                Array.Clear(players, half * HALF_SIZE, HALF_SIZE);
            }
        }
        return players;
    }

    // The players who won the given match, which must be finished.
    public EmployeeData[] GetMatchWinners(int matchIndex)
    {
        Match match = _matches[matchIndex];
        return match.Placement.AsSpan(0, match.WinnerCount).ToArray();
    }

    // The players in the next match. The tournament must not be finished.
    public EmployeeData[] GetNextMatchPlayers()
    {
        return GetMatchPlayers(NextMatchIndex, NextMatchIndex);
    }

    // How many players win the next match: one in the final match, two everywhere else. The tournament must not be finished.
    public int GetNextMatchWinnerCount()
    {
        return _matches[NextMatchIndex].WinnerCount;
    }

    // Moves the winners of the next match on. Once a whole winners bracket round is finished, its losers are drawn into the losers bracket.
    // Expects players ordered from first to last place.
    public void FinishNextMatch(EmployeeData[] placement)
    {
        Match match = _matches[NextMatchIndex];
        match.Placement = (EmployeeData[])placement.Clone();
        if (match.WinnersMatch != null)
        {
            Array.Copy(placement, 0, match.WinnersMatch.Players, match.WinnersHalf * HALF_SIZE, HALF_SIZE);
        }
        NextMatchIndex++;

        if (match.LosersRound != null)
        {
            // Matches are stored from top to bottom.
            List<Match> finishedRound = _bracketMatches[BracketType.Winners].FindAll(other => other.LosersRound == match.LosersRound);
            if (finishedRound.TrueForAll(other => other.Placement != null))
            {
                DrawLosersRound(finishedRound, match.LosersRound);
            }
        }
    }

    // Spreads the real players evenly between the first round matches, and as far apart in the bracket as possible. AI fill the remaining spots.
    // Who goes where is random, but the matches that get the most real players are always the same.
    private void SeedFirstRound()
    {
        // The order matches are given players in. Each one is as far as possible from the ones before it: 0, 4, 2, 6, 1, 5, 3, 7.
        List<int> matchOrder = new List<int> { 0 };
        while (matchOrder.Count < FIRST_ROUND_MATCH_COUNT)
        {
            List<int> topMatches = matchOrder.ConvertAll(match => match * 2);
            List<int> bottomMatches = matchOrder.ConvertAll(match => match * 2 + 1);
            matchOrder = topMatches.Concat(bottomMatches).ToList();
        }

        EmployeeData[] realPlayers = Array.FindAll(Players, IsRealPlayer);
        EmployeeData[] aiPlayers = Array.FindAll(Players, player => IsRealPlayer(player) == false);
        Random.Shared.Shuffle(realPlayers);
        Random.Shared.Shuffle(aiPlayers);
        EmployeeData[] seeding = realPlayers.Concat(aiPlayers).ToArray();

        List<Match> firstRound = _bracketMatches[BracketType.Winners].GetRange(0, FIRST_ROUND_MATCH_COUNT);
        for (int i = 0; i < seeding.Length; i++)
        {
            firstRound[matchOrder[i % FIRST_ROUND_MATCH_COUNT]].Players[i / FIRST_ROUND_MATCH_COUNT] = seeding[i];
        }
        foreach (Match match in firstRound)
        {
            // Otherwise real players would always be listed first.
            Random.Shared.Shuffle(match.Players);
        }
    }

    private static bool IsRealPlayer(EmployeeData player)
    {
        return player.PlayerName.Length > 0;
    }

    // Places the losers of a finished winners bracket round in a losers bracket round, with as few rematches as possible.
    // Everyone moving up from the last losers bracket round must already be in place.
    private void DrawLosersRound(List<Match> winnersRound, List<Match> losersRound)
    {
        List<EmployeeData> dropped = new List<EmployeeData>();
        foreach (Match match in winnersRound)
        {
            dropped.AddRange(match.Placement.Skip(match.WinnerCount));
        }

        // Everyone already in the round is kept. The players being drawn are swapped between the other spots.
        int[][] round = losersRound.Select(match => Array.ConvertAll(match.Players, player => Array.IndexOf(Players, player))).ToArray();
        List<(int Match, int Spot)> openSpots = new List<(int Match, int Spot)>();
        for (int i = 0; i < losersRound.Count; i++)
        {
            for (int spot = 0; spot < PLAYERS_PER_MATCH; spot++)
            {
                if (losersRound[i].IsDropHalf[spot / HALF_SIZE])
                {
                    openSpots.Add((i, spot));
                }
            }
        }

        int[,] costs = GetRematchCosts();

        int[] draw = dropped.Select(player => Array.IndexOf(Players, player)).ToArray();
        int[] bestDraw = null;
        int bestCost = int.MaxValue;
        for (int attempt = 0; attempt < DRAW_ATTEMPT_COUNT && bestCost > 0; attempt++)
        {
            Random.Shared.Shuffle(draw);
            for (int i = 0; i < openSpots.Count; i++)
            {
                round[openSpots[i].Match][openSpots[i].Spot] = draw[i];
            }
            ImproveDraw(round, openSpots, costs);

            int cost = round.Sum(match => GetMatchCost(match, costs));
            if (cost < bestCost)
            {
                bestCost = cost;
                bestDraw = openSpots.Select(open => round[open.Match][open.Spot]).ToArray();
            }
        }

        for (int i = 0; i < openSpots.Count; i++)
        {
            losersRound[openSpots[i].Match].Players[openSpots[i].Spot] = Players[bestDraw[i]];
        }
    }

    // Swaps players between the open spots until no single swap lowers the cost of the round.
    private static void ImproveDraw(int[][] round, List<(int Match, int Spot)> openSpots, int[,] costs)
    {
        bool improved = true;
        while (improved)
        {
            improved = false;
            for (int i = 0; i < openSpots.Count; i++)
            {
                for (int j = i + 1; j < openSpots.Count; j++)
                {
                    if (openSpots[i].Match == openSpots[j].Match)
                    {
                        continue;
                    }

                    int[] first = round[openSpots[i].Match];
                    int[] second = round[openSpots[j].Match];
                    int firstSpot = openSpots[i].Spot;
                    int secondSpot = openSpots[j].Spot;
                    int oldCost = GetMatchCost(first, costs) + GetMatchCost(second, costs);
                    (first[firstSpot], second[secondSpot]) = (second[secondSpot], first[firstSpot]);
                    if (GetMatchCost(first, costs) + GetMatchCost(second, costs) < oldCost)
                    {
                        improved = true;
                    }
                    else
                    {
                        (first[firstSpot], second[secondSpot]) = (second[secondSpot], first[firstSpot]);
                    }
                }
            }
        }
    }

    // The total cost of every pair of players in a match. Players are given by their position in Players.
    private static int GetMatchCost(int[] match, int[,] costs)
    {
        int cost = 0;
        for (int i = 0; i < match.Length; i++)
        {
            for (int j = i + 1; j < match.Length; j++)
            {
                cost += costs[match[i], match[j]];
            }
        }
        return cost;
    }

    // How bad it would be for each pair of players to meet again, based on every match finished so far.
    private int[,] GetRematchCosts()
    {
        int[,] costs = new int[Players.Length, Players.Length];
        foreach (Match match in _matches)
        {
            if (match.Placement == null)
            {
                continue;
            }

            foreach (EmployeeData player in match.Placement)
            {
                foreach (EmployeeData opponent in match.Placement)
                {
                    if (player == opponent)
                    {
                        continue;
                    }

                    int cost = MIXED_REMATCH_COST;
                    if (IsRealPlayer(player) == IsRealPlayer(opponent))
                    {
                        cost = IsRealPlayer(player) ? REAL_REMATCH_COST : AI_REMATCH_COST;
                    }
                    costs[Array.IndexOf(Players, player), Array.IndexOf(Players, opponent)] += cost;
                }
            }
        }
        return costs;
    }

    // Whether the next match has no real players in it. The tournament must not be finished.
    public bool IsNextMatchAllAI()
    {
        return Array.Exists(GetNextMatchPlayers(), IsRealPlayer) == false;
    }

    // Finishes the next match without playing it, with random winners.
    public void SkipNextMatch()
    {
        EmployeeData[] placement = GetNextMatchPlayers();
        Random.Shared.Shuffle(placement);
        FinishNextMatch(placement);
    }

    // Employee data isn't in the tree, so it must be freed by hand once the tournament is over.
    public void FreePlayers()
    {
        foreach (EmployeeData player in Players)
        {
            player.Free();
        }
    }

    // Lays out both brackets and the final match, then decides the order they're played in.
    private void BuildMatches()
    {
        // Winners bracket: 8, 4, 2, then 1 match. The winners of two matches in a row meet in the next round.
        List<List<Match>> winnersRounds = new List<List<Match>>();
        for (int count = FIRST_ROUND_MATCH_COUNT; count >= 1; count /= 2)
        {
            List<Match> round = CreateRound(BracketType.Winners, count);
            if (winnersRounds.Count > 0)
            {
                List<Match> previous = winnersRounds[^1];
                for (int i = 0; i < previous.Count; i++)
                {
                    FeedWinners(previous[i], round[i / 2], i % 2);
                }
            }
            winnersRounds.Add(round);
        }

        // Losers bracket: each round takes the winners of the last losers round, plus the losers of the winners round of the same number.
        // With 32 players that's 4, 4, 3, 2, then 1 match.
        List<List<Match>> losersRounds = new List<List<Match>>();
        List<Match> moving = new List<Match>();
        for (int roundNumber = 0; ; roundNumber++)
        {
            List<Match> dropping = roundNumber < winnersRounds.Count ? new List<Match>(winnersRounds[roundNumber]) : new List<Match>();
            int groupCount = moving.Count + dropping.Count;
            if (groupCount < 2)
            {
                break;
            }

            List<Match> round = CreateRound(BracketType.Losers, groupCount / 2);
            // Who drops into which match is drawn once the winners round is finished, to avoid rematches.
            foreach (Match match in dropping)
            {
                match.LosersRound = round;
            }

            // Matches with only players from the losers bracket come first, then ones split between the brackets, then ones with only dropped players.
            int mixedCount = Mathf.Min(moving.Count, dropping.Count);
            int onlyMovingCount = (moving.Count - mixedCount) / 2;
            int movingIndex = 0;
            for (int i = 0; i < round.Count; i++)
            {
                for (int half = 0; half < 2; half++)
                {
                    bool fromMoving = i < onlyMovingCount || (i < onlyMovingCount + mixedCount && half == 0);
                    if (fromMoving)
                    {
                        FeedWinners(moving[movingIndex++], round[i], half);
                    }
                    else
                    {
                        round[i].Feeders[half] = dropping.ToArray();
                        round[i].IsDropHalf[half] = true;
                    }
                }
            }

            losersRounds.Add(round);
            moving = round;
        }

        // The final match: the winners of the winners bracket on top, and of the losers bracket on the bottom.
        Match final = CreateRound(BracketType.Final, 1)[0];
        FeedWinners(winnersRounds[^1][0], final, 0);
        FeedWinners(losersRounds[^1][0], final, 1);

        ScheduleMatches(winnersRounds, losersRounds, final);
    }

    // Adds a round of matches to the end of its bracket.
    private List<Match> CreateRound(BracketType bracket, int count)
    {
        List<Match> round = new List<Match>();
        for (int i = 0; i < count; i++)
        {
            round.Add(new Match { Bracket = bracket });
        }

        if (_bracketMatches.ContainsKey(bracket) == false)
        {
            _bracketMatches[bracket] = new List<Match>();
        }
        _bracketMatches[bracket].AddRange(round);
        return round;
    }

    // Sends the winners of a match to a half of another match.
    private static void FeedWinners(Match from, Match to, int half)
    {
        from.WinnersMatch = to;
        from.WinnersHalf = half;
        to.Feeders[half] = new Match[] { from };
    }

    // Plays the winners bracket round by round, but switches to a losers bracket round as soon as all of its players are decided.
    // The final match is last.
    private void ScheduleMatches(List<List<Match>> winnersRounds, List<List<Match>> losersRounds, Match final)
    {
        List<Match> order = new List<Match>();
        int nextWinnersRound = 0;
        int nextLosersRound = 0;
        while (nextWinnersRound < winnersRounds.Count || nextLosersRound < losersRounds.Count)
        {
            List<Match> round;
            if (nextLosersRound < losersRounds.Count && IsRoundReady(losersRounds[nextLosersRound]))
            {
                round = losersRounds[nextLosersRound++];
            }
            else
            {
                round = winnersRounds[nextWinnersRound++];
            }

            foreach (Match match in round)
            {
                match.Index = order.Count;
                order.Add(match);
            }
        }

        final.Index = order.Count;
        order.Add(final);
        _matches = order.ToArray();
    }

    // Whether every match that fills the given round has been scheduled.
    private static bool IsRoundReady(List<Match> round)
    {
        return round.TrueForAll(match => Array.TrueForAll(match.Feeders, feeders => Array.TrueForAll(feeders, feeder => feeder.Index >= 0)));
    }

    // Each AI gets a sprite and color combination that nobody else has, for as long as there are any left.
    // Each also gets a random name that nobody else has.
    private static void FillWithAI(List<EmployeeData> players)
    {
        HashSet<string> usedNames = new HashSet<string>();
        foreach (EmployeeData player in players)
        {
            usedNames.Add(NormalizeName(player.PlayerName));
        }
        List<string> unusedNames = new List<string>(AINames.NAMES);
        unusedNames.RemoveAll(name => usedNames.Contains(NormalizeName(name)));
        Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(unusedNames));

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
            // There are more names than AI, but fall back to the default name just in case.
            if (unusedNames.Count > 0)
            {
                ai.AIName = unusedNames[^1];
                unusedNames.RemoveAt(unusedNames.Count - 1);
            }
            players.Add(ai);
        }
    }

    // Names are the same if they only differ by case or whitespace.
    private static string NormalizeName(string name)
    {
        return string.Concat(name.Where(character => char.IsWhiteSpace(character) == false)).ToLowerInvariant();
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
