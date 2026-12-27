/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.ValveConstants.Protobuf;

namespace Match;

public static class PlayerHelper
{
    public static CCSPlayerController? GetPlayerFromSteamID(ulong steamID)
    {
        return GetConnectedAndLoadingHumans().FirstOrDefault(p => p.SteamID == steamID);
    }

    public static IEnumerable<CCSPlayerController> GetAllPlayers()
    {
        return Utilities.GetPlayers().Where(p => !p.IsHLTV);
    }

    public static IEnumerable<CCSPlayerController> GetAllValidPlayers()
    {
        return GetAllPlayers().Where(p => p.IsValid);
    }

    public static IEnumerable<CCSPlayerController> GetT()
    {
        return GetAllValidPlayers().Where(p => p.Team == CsTeam.Terrorist);
    }

    public static IEnumerable<CCSPlayerController> GetCT()
    {
        return GetAllValidPlayers().Where(p => p.Team == CsTeam.CounterTerrorist);
    }

    public static IEnumerable<CCSPlayerController> GetSpectators()
    {
        return GetAllValidPlayers().Where(p => p.Team == CsTeam.Spectator);
    }

    public static IEnumerable<CCSPlayerController> GetHumansInTeams()
    {
        return GetHumans()
            .Where(p =>
                p.Pawn.Value?.TeamNum == (int)CsTeam.CounterTerrorist
                || p.Pawn.Value?.TeamNum == (int)CsTeam.Terrorist
            );
    }

    public static IEnumerable<CCSPlayerController> GetHumans()
    {
        return GetAllValidPlayers().Where(p => !p.IsBot);
    }

    // `Utilities.GetPlayers` skips players still loading.
    private static IEnumerable<CCSPlayerController> GetConnectedAndLoadingHumans()
    {
        return GetSlotControllers()
            .Where(p => !p.IsBot && !p.IsHLTV && p.Connected != PlayerConnectedState.Disconnecting);
    }

    private static IEnumerable<CCSPlayerController> GetSlotControllers()
    {
        for (var slot = 0; slot < Server.MaxPlayers; slot++)
            if (
                Utilities.GetPlayerFromSlot(slot) is
                {
                    IsValid: true,
                    Connected: PlayerConnectedState.Connected
                        or PlayerConnectedState.Connecting
                        or PlayerConnectedState.Reconnecting
                        or PlayerConnectedState.Disconnecting
                } player
            )
                yield return player;
    }

    public static int GetOccupiedSlots()
    {
        return GetSlotControllers().Count();
    }

    public static void KickAllBots(string reason)
    {
        foreach (var player in GetAllValidPlayers())
            if (player.IsBot)
                player.Kick(reason, NetworkDisconnectionReason.NETWORK_DISCONNECT_KICKED);
    }

    public static void KickAllHumans(string reason)
    {
        foreach (var player in GetConnectedAndLoadingHumans())
            player.Kick(
                reason,
                NetworkDisconnectionReason.NETWORK_DISCONNECT_REJECT_RESERVED_FOR_LOBBY
            );
    }

    public static void UpdateScoreboard()
    {
        var @event = new EventNextlevelChanged(true);
        @event.FireEvent(false);
    }

    public static void ClearClans()
    {
        bool didUpdatePlayers = false;
        foreach (var player in GetHumans())
            if (player.SetClan(""))
                didUpdatePlayers = true;
        if (didUpdatePlayers)
            UpdateScoreboard();
    }

    public static void PrintToChatAllRepeat(string message, int amount = 3)
    {
        for (var n = 0; n < amount; n++)
            Server.PrintToChatAll(message);
    }
}
