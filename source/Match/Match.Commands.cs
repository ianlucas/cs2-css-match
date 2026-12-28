/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Core.Attributes.Registration;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Utils;
using Match.Events;

namespace Match;

public partial class Match
{
    [ConsoleCommand(
        "match_status",
        "Display the current match status, including state, teams, and players."
    )]
    public void OnMatchStatusCommand(CCSPlayerController? caller, CommandInfo info)
    {
        if (!info.IsSentByAdmin())
            return;
        var message = "[MatchPlugin Status]\n\n";
        message += $"Mode: {(Rules.IsReserved ? "reserved" : "scrim")}\n";
        message += $"State: {Rules.State.GetType().Name}\n";
        message += $"Id: {Rules.Id ?? "(No ID)"}\n";
        message += $"Loaded from file?: {Rules.IsMatchLoaded}\n";
        message += "\n";
        foreach (var team in Rules.Teams)
        {
            message += $"[Team {team.Index}]\n";
            if (team.Players.Count == 0)
                message += "No players.\n";
            foreach (var player in team.Players)
            {
                message += $"{player.Name}";
                if (team.InGameLeader == player)
                    message += "[L]";
                message += player.Handle?.Team switch
                {
                    null => " (Disconnected)",
                    CsTeam.Terrorist => " (Terrorist)",
                    CsTeam.CounterTerrorist => " (CT)",
                    CsTeam.Spectator => " (Spectator)",
                    var other => $" (Other={other})",
                };
                message += "\n";
            }
        }
        caller?.PrintToConsole(message);
        Console.WriteLine(message);
    }

    [ConsoleCommand("css_map", "Change to the specified map (must start with \"de_\").")]
    public void OnMapCommand(CCSPlayerController? _, CommandInfo info)
    {
        if (!info.IsSentByAdmin() || info.ArgCount != 2 || Rules.IsSeriesStarted)
            return;
        var mapName = info.GetArg(1).ToLower().Trim();
        if (!mapName.StartsWith("de_"))
            return;
        Runtime.Log(
            sendToChat: true,
            message: Localizer["match.admin_map", Rules.GetChatPrefix(true), info.GetSenderName()]
        );
        Server.ExecuteCommand($"changelevel {mapName}");
    }

    [ConsoleCommand("css_restart", "Reset and restart the match plugin.")]
    public void OnRestartCommand(CCSPlayerController? _, CommandInfo info)
    {
        if (!info.IsSentByAdmin())
            return;
        Runtime.Log(
            sendToChat: true,
            message: Localizer[
                "match.admin_restart",
                Rules.GetChatPrefix(true),
                info.GetSenderName()
            ]
        );
        Rules.WaitForNextMatch();
    }

    [ConsoleCommand("match_load", "Load a match configuration from a JSON file.")]
    public void OnMatchLoadCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (!info.IsSentByAdmin() || info.ArgCount != 2)
            return;
        if (!Rules.IsReserved)
        {
            FailMatchLoad(
                info.ReplyToCommand,
                "Matches can only be loaded when match_mode is \"reserved\"."
            );
            return;
        }
        // A team that didn't ready up in time may have forfeited, and the result isn't sent yet.
        if (
            Rules.State is not (IdleState or ReadyupWarmupState)
            || Rules.MapEndResult != null
            || Rules.Teams.Any(t => t.IsSurrendered)
        )
        {
            FailMatchLoad(info.ReplyToCommand, "A match is already being played.");
            return;
        }
        var path = MatchConfig.ResolvePath(info.GetArg(1).Trim());
        MatchConfig config;
        try
        {
            config = MatchConfig.Read(path);
        }
        catch (Exception ex)
        {
            FailMatchLoad(info.ReplyToCommand, ex.Message);
            return;
        }
        Rules.SendEvent(PreLoadMatchConfigEvent.Create(filename: path));
        foreach (var (name, value) in config.Cvars ?? [])
        {
            var command = $"{name} {value}";
            Runtime.Log($"Executing command: {command}");
            Server.ExecuteCommand(command);
        }
        // The commands above only run on the next frame.
        Server.NextWorldUpdate(() =>
        {
            if (config.Maplist.Count > 1 && !Rules.IsOvertimeEnabled)
                FailMatchLoad(
                    Reply,
                    "A match with more than one map needs overtime, but match_ot_max_rounds is 0."
                );
            else
                Rules.LoadMatch(config);
        });

        // The game frees what `info` points to once the command returns.
        void Reply(string message)
        {
            if (player == null)
                Server.PrintToConsole(message);
            else if (player.IsValid)
                player.PrintToConsole(message);
        }
    }

    private static void FailMatchLoad(Action<string> reply, string reason)
    {
        Runtime.Log($"Failed to load match: {reason}", force: true);
        reply($"Failed to load match: {reason}");
        Rules.SendEvent(LoadMatchConfigFailedEvent.Create(reason));
    }
}
