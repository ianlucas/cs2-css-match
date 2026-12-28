/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;
using CounterStrikeSharp.API.Modules.Utils;
using CounterStrikeSharp.API.ValveConstants.Protobuf;

namespace Match;

public partial class Match
{
    public HookResult OnChangeTeamPre(DynamicHook hook)
    {
        var controller = hook.GetParam<CCSPlayerController>(0);
        if (controller.IsValid && !controller.IsBot && Rules.AreTeamsLocked)
        {
            var team = (int)Rules.GetLockedTeam(controller.GetState());
            if (hook.GetParam<int>(1) != team)
            {
                hook.SetParam(1, team);
                return HookResult.Changed;
            }
        }
        return HookResult.Continue;
    }

    public HookResult OnMaintainBotQuotaPre(DynamicHook hook)
    {
        if (!ConVars.IsBots.Value)
        {
            if (_didKickBots)
                return HookResult.Stop;
            PlayerHelper.KickAllBots("Kicked by match_bots' ConVar.");
            _didKickBots = true;
            return HookResult.Stop;
        }
        var isWaitingForPlayers =
            Rules.State is ReadyupWarmupState && !PlayerHelper.GetHumans().Any();
        if (Rules.State is IdleState || isWaitingForPlayers)
        {
            PlayerHelper.KickAllBots("Kicked by match_bots' ConVar.");
            return HookResult.Stop;
        }
        var neededPerTeam = ConVars.PlayersNeededPerTeam.Value;
        var teams = new[]
        {
            (Team: CsTeam.CounterTerrorist, Players: PlayerHelper.GetCT().ToList()),
            (Team: CsTeam.Terrorist, Players: PlayerHelper.GetT().ToList()),
        };
        var botsToKick = PlayerHelper.GetSpectators().Where(p => p.IsBot).ToList();
        foreach (var (_, players) in teams)
            if (
                players.Count > neededPerTeam
                && players.Find(p => p.IsBot && !p.IsControlledByPlayer())
                    is CCSPlayerController bot
            )
                botsToKick.Add(bot);
        foreach (var bot in botsToKick)
            bot.Kick(
                "Kicked by match_bots' ConVar.",
                NetworkDisconnectionReason.NETWORK_DISCONNECT_KICKED
            );
        // A kicked bot's controller stays in its slot until the next frame starts, and a bot added
        // before that takes over the dying controller, which crashes the server.
        if (botsToKick.Count > 0)
            return HookResult.Stop;
        var botManager = new CCSBotManager(hook.GetParam<nint>(0));
        var freeSlots = Server.MaxPlayers - PlayerHelper.GetOccupiedSlots();
        var didAddBot = false;
        foreach (var (team, players) in teams)
            if (players.Count < neededPerTeam && freeSlots-- > 0)
                didAddBot |= botManager.BotAddCommand(team);
        // Bots only get a team after `player_connect`, and no other event tells they connected.
        if (didAddBot)
            Rules.SynchronizeBots();
        return HookResult.Stop;
    }
}
