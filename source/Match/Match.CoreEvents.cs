/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Entities;
using CounterStrikeSharp.API.ValveConstants.Protobuf;
using Match.Events;

namespace Match;

public partial class Match
{
    private void OnBotsChanged()
    {
        if (ConVars.IsBots.Value)
            _didKickBots = false;
    }

    private void OnModeChanged()
    {
        // ConVars report being set to the value they already have, which configs do on every map.
        if (ConVars.Mode.Value == _mode)
            return;
        _mode = ConVars.Mode.Value;
        if (!Rules.IsReserved && ConVars.Mode.Value != "scrim")
            Runtime.Log(
                $"Unknown match_mode \"{ConVars.Mode.Value}\", using \"scrim\".",
                force: true
            );
        // A match that is being played isn't interrupted, the next one uses the new mode.
        if (!_isMapStarting && !Rules.IsSeriesStarted)
            Rules.WaitForNextMatch();
    }

    private void OnReservedKickIdleChanged()
    {
        if (Rules.State is IdleState && Rules.IsClosed)
            PlayerHelper.KickAllHumans(Rules.ClosedKickReason);
    }

    public void OnMapStart(string _)
    {
        _isMapStarting = true;
    }

    public void OnTick()
    {
        if (_isMapStarting)
        {
            _isMapStarting = false;
            OnMapStarted();
        }
    }

    private void OnMapStarted()
    {
        OnBotsChanged();
        // A level change after the intermission skips the round prestart that finishes the map, so
        // it's finished here.
        if (Rules.MapEndResult != null)
            Rules.FinishMap();
        else
            Rules.ResumeSeries();
    }

    public void OnClientAuthorized(int playerSlot, SteamID _)
    {
        var player = Utilities.GetPlayerFromSlot(playerSlot);
        if (player == null || player.IsBot)
            return;
        if (Rules.IsClosed)
        {
            RejectPlayer(player);
            return;
        }
        var playerState = player.GetState();
        if (playerState != null)
        {
            if (playerState.Name == "")
                playerState.Name = player.PlayerName;
            playerState.Handle = player;
        }
        Rules.SendEvent(PlayerConnectedEvent.Create(player));
    }

    private static void RejectPlayer(CCSPlayerController player) =>
        player.Kick(
            Rules.ClosedKickReason,
            NetworkDisconnectionReason.NETWORK_DISCONNECT_REJECT_RESERVED_FOR_LOBBY
        );

    public void OnClientDisconnect(int playerSlot)
    {
        var player = Utilities.GetPlayerFromSlot(playerSlot);
        if (player != null && !player.IsBot)
            player.GetState()?.Handle = null;
    }
}
