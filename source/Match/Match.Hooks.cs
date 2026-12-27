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
        if (controller.IsValid && !controller.IsBot && Rules.AreTeamsLocked())
        {
            var playerState = controller.GetState();
            var team = hook.GetParam<int>(1);
            var lockedTeam =
                playerState != null ? (int)playerState.Team.CurrentTeam : (int)CsTeam.Spectator;
            if (team != lockedTeam)
            {
                hook.SetParam(1, lockedTeam);
                return HookResult.Changed;
            }
        }
        return HookResult.Continue;
    }

    public HookResult OnMaintainBotQuotaPre(DynamicHook hook)
    {
        if (!ConVars.IsBots.Value)
        {
            if (DidKickBots)
                return HookResult.Stop;
            PlayerHelper.KickAllBots("Kicked by match_bots' ConVar.");
            DidKickBots = true;
            return HookResult.Stop;
        }
        var connectedHumans = PlayerHelper.GetActualPlayers();
        if (!connectedHumans.Any() && Rules.State is ReadyupWarmupState)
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
                && players.Find(p => p.IsBot) is CCSPlayerController bot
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
        var freeSlots = Server.MaxPlayers - PlayerHelper.GetOccupiedSlots();
        foreach (var (team, players) in teams)
            if (players.Count < neededPerTeam && freeSlots-- > 0)
                AddBot(hook.GetParam<nint>(0), team);
        return HookResult.Stop;
    }

    // Unlike the bot_add commands, which are queued, this adds the bot right away, so nobody can
    // disconnect between checking the slots and taking one.
    private static void AddBot(nint botManager, CsTeam team)
    {
        const int anyWeaponType = 12;
        const int defaultDifficulty = 4;
        Natives.CCSBotManager_BotAddCommand.Invoke(
            botManager,
            (int)team,
            0,
            nint.Zero,
            anyWeaponType,
            defaultDifficulty
        );
    }
}
