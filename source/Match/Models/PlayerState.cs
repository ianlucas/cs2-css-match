/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API.Core;

namespace Match;

public class PlayerState(
    ulong steamId,
    string name,
    PlayerTeam team,
    CCSPlayerController? handle = null,
    bool isBot = false
)
{
    public bool IsReady = false;

    // Null once they leave, as CounterStrikeSharp throws when a controller that is gone is read.
    public CCSPlayerController? Handle
    {
        get => field is { IsValid: true } ? field : null;
        set;
    } = handle;

    public Dictionary<string, DamageReport> DamageReport = [];

    public string Name = name;

    public PlayerTeam Team = team;

    public ulong SteamID = steamId;

    public bool IsBot = isBot;

    public string Key => IsBot ? Name : SteamID.ToString();

    public ulong EventSteamID => IsBot ? Rules.GetBotSteamID(Name) : SteamID;

    public PlayerStats Stats = new(isBot ? Rules.GetBotSteamID(name) : steamId);

    public void LeaveTeam()
    {
        Team.RemovePlayer(this);
    }
}
