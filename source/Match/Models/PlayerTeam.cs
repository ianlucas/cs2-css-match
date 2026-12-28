/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace Match;

public class PlayerTeam(CsTeam initialTeam)
{
    private readonly CsTeam _initialTeam = initialTeam;

    private PlayerTeam? _opposition;

    public readonly List<PlayerState> Players = [];

    public readonly List<ulong> SurrenderVotes = [];

    public readonly int Index = (byte)initialTeam - 2;

    public CsTeam StartingTeam = initialTeam;

    public PlayerState? InGameLeader = null;

    public string Name = "";

    public string Id = "";

    public bool HasRequestedUnpause = false;

    public bool IsSurrendered = false;

    // The side the team was on when the map was forfeited. The game then ends the match, and if it
    // was the first round of a half, it goes back to telling the sides of the previous one.
    public CsTeam? ForfeitSide = null;

    // When the team loses for being abandoned, in seconds. Null if someone is playing for it.
    public long? ForfeitsAt = null;

    public int SeriesScore = 0;

    public TeamStats Stats = new();

    public bool IsReady => Players.All(p => p.IsReady);

    // Whether the team had people playing for it, and all of them left.
    public bool IsAbandoned
    {
        get
        {
            var humans = Players.Where(p => !p.IsBot).ToList();
            return humans.Count > 0 && humans.All(p => p.Handle == null);
        }
    }

    public PlayerTeam Opposition
    {
        get
        {
            if (_opposition == null)
                throw new ArgumentException("No opposition available.");
            return _opposition;
        }
        set { _opposition = value; }
    }

    public CsTeam CurrentTeam
    {
        get =>
            ForfeitSide
            ?? (
                EntityHelper.GetGameRules()?.AreTeamsPlayingSwitchedSides() == true
                    ? StartingTeam.Toggle()
                    : StartingTeam
            );
    }

    public string ServerName =>
        Name == ""
            ? InGameLeader != null
                ? $"team_{InGameLeader.Name}"
                : ""
            : Name;

    public string DisplayName =>
        Name == ""
            ? InGameLeader != null
                ? $"team_{InGameLeader.Name}"
                : Runtime.Plugin.Localizer[CurrentTeam == CsTeam.Terrorist ? "match.t" : "match.ct"]
            : Name;

    public CCSTeam? Manager =>
        Utilities
            .FindAllEntitiesByDesignerName<CCSTeam>("cs_team_manager")
            .FirstOrDefault(t => t.TeamNum == (byte)CurrentTeam);

    public int Score
    {
        get => Manager?.Score ?? 0;
        set
        {
            if (Manager is { } manager)
                manager.Score = value;
        }
    }

    public void Reset()
    {
        Players.Clear();
        SurrenderVotes.Clear();
        StartingTeam = _initialTeam;
        InGameLeader = null;
        Id = "";
        Name = "";
        HasRequestedUnpause = false;
        IsSurrendered = false;
        ForfeitSide = null;
        ForfeitsAt = null;
        SeriesScore = 0;
        Stats = new();
    }

    public void LoadConfig(MatchConfigTeam config)
    {
        Id = config.Id ?? "";
        Name = config.Name ?? "";
        SeriesScore = config.SeriesScore ?? 0;
        foreach (var (steamId, name) in config.Players ?? [])
        {
            var handle = PlayerHelper.GetPlayerFromSteamID(steamId);
            var player = new PlayerState(
                steamId,
                name == "" ? handle?.PlayerName ?? "" : name,
                this,
                handle
            );
            AddPlayer(player);
            if (steamId.ToString() == config.LeaderId)
                InGameLeader = player;
        }
    }

    public void AddPlayer(PlayerState player)
    {
        Players.Add(player);
        InGameLeader ??= player;
    }

    public PlayerState AddPlayer(CCSPlayerController handle)
    {
        var player = new PlayerState(handle.SteamID, handle.PlayerName, this, handle);
        AddPlayer(player);
        return player;
    }

    public bool CanAddPlayer()
    {
        return Players.Count < ConVars.PlayersNeededPerTeam.Value;
    }

    public void RemovePlayer(PlayerState player)
    {
        Players.Remove(player);
        if (InGameLeader == player)
            InGameLeader = Players.FirstOrDefault();
    }

    public void SendChat(string message)
    {
        foreach (var player in Players)
            player.Handle?.PrintToChat(message);
    }
}
