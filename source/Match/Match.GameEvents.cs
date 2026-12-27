/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using CounterStrikeSharp.API.ValveConstants.Protobuf;
using Match.Get5.Events;

namespace Match;

public partial class Match
{
    public HookResult OnPlayerChat(EventPlayerChat @event, GameEventInfo _)
    {
        var player = Utilities.GetPlayerFromUserid(@event.Userid);
        if (player == null)
            return HookResult.Continue;
        var message = @event.Text.Trim();
        if (message.Length == 0)
            return HookResult.Continue;
        Rules.SendEvent(
            OnPlayerSayEvent.Create(player, @event.Teamonly ? "say_team" : "say", message)
        );
        return HookResult.Continue;
    }

    // Other plugins can take a while to tell who is an admin after Steam authorizes them, so this
    // waits until they finish loading. Before that, they have no team.
    public HookResult OnPlayerConnectFull(EventPlayerConnectFull @event, GameEventInfo _)
    {
        var player = @event.Userid;
        if (
            Rules.State is SeriesEndedState
            && player != null
            && !player.IsBot
            && !player.IsHLTV
            && !player.IsRootAdmin()
        )
            player.Kick(
                Rules.SeriesEndedKickReason,
                NetworkDisconnectionReason.NETWORK_DISCONNECT_REJECT_RESERVED_FOR_LOBBY
            );
        return HookResult.Continue;
    }

    public HookResult OnPlayerDisconnect(EventPlayerDisconnect @event, GameEventInfo _)
    {
        var player = @event.Userid;
        if (player != null && !player.IsBot)
            Rules.SendEvent(OnPlayerDisconnectedEvent.Create(player));
        return HookResult.Continue;
    }
}
