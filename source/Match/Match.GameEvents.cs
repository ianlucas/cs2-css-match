/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;
using Match.Events;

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
            PlayerSayEvent.Create(player, @event.Teamonly ? "say_team" : "say", message)
        );
        return HookResult.Continue;
    }

    // Steam can authorize players before they have a controller, so what `OnClientAuthorized` does with
    // it is made sure of here.
    public HookResult OnPlayerConnectFull(EventPlayerConnectFull @event, GameEventInfo _)
    {
        var player = @event.Userid;
        if (player == null || player.IsBot)
            return HookResult.Continue;
        if (Rules.IsClosed)
            RejectPlayer(player);
        else
            player.GetState()?.Handle = player;
        return HookResult.Continue;
    }

    public HookResult OnPlayerDisconnect(EventPlayerDisconnect @event, GameEventInfo _)
    {
        var player = @event.Userid;
        if (player == null)
            return HookResult.Continue;
        if (!player.IsBot)
            Rules.SendEvent(PlayerDisconnectedEvent.Create(player));
        // The states react to this event too, and need to know that the player is gone.
        player.GetState()?.Handle = null;
        return HookResult.Continue;
    }
}
