/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using CounterStrikeSharp.API.Modules.Utils;
using Match.Events;

namespace Match;

public partial class LiveState
{
    // The pause the game is in, if any.
    private (PlayerTeam? Team, string Type)? _pause = null;

    // The team that asked for a friendly pause, which the game only starts on the next freeze time.
    private PlayerTeam? _friendlyPauseTeam = null;

    public void DetectPauseChange()
    {
        var gameRules = EntityHelper.GetGameRules();
        if (gameRules == null || !gameRules.FreezePeriod)
            return;
        (PlayerTeam?, string)? pause =
            gameRules.TerroristTimeOutActive
                ? (Rules.GetTeamByCurrentSide(CsTeam.Terrorist), "team")
            : gameRules.CTTimeOutActive
                ? (Rules.GetTeamByCurrentSide(CsTeam.CounterTerrorist), "team")
            : gameRules.TechnicalTimeOut ? (null, "technical")
            : !gameRules.MatchWaitingForResume ? null
            : _friendlyPauseTeam != null ? (_friendlyPauseTeam, "tactical")
            : (null, "admin");
        if (pause.HasValue == _pause.HasValue)
            return;
        if (pause is (var team, var type))
        {
            // A friendly pause was already announced when the team asked for it.
            if (type != "tactical")
                AnnouncePause(team, type);
            Rules.SendEvent(PauseBeganEvent.Create(team, type));
        }
        else if (_pause is (var pausedTeam, var pausedType))
            Rules.SendEvent(MatchUnpausedEvent.Create(pausedTeam, pausedType));
        _pause = pause;
    }

    private static void AnnouncePause(PlayerTeam? team, string pauseType)
    {
        if (team != null)
            Server.PrintToChatAll(
                Runtime.Plugin.Localizer[
                    "match.pause_start",
                    Rules.GetChatPrefix(),
                    team.DisplayName
                ]
            );
        Rules.SendEvent(MatchPausedEvent.Create(team, pauseType));
    }

    public void OnPauseCommand(CCSPlayerController? player, CommandInfo _)
    {
        var team = player?.GetState()?.Team;
        if (team == null)
            return;
        if (!ConVars.IsFriendlyPause.Value)
        {
            player?.ExecuteClientCommandFromServer("callvote StartTimeOut");
            return;
        }
        if (IsWaitingForResume())
            return;
        Rules.ClearUnpauseRequests();
        _friendlyPauseTeam = team;
        AnnouncePause(team, "tactical");
        Server.ExecuteCommand("mp_pause_match");
    }

    public void OnUnpauseCommand(CCSPlayerController? player, CommandInfo info)
    {
        var team = player?.GetState()?.Team;
        if (team != null && ConVars.IsFriendlyPause.Value && IsWaitingForResume())
            RequestUnpause(team);
        else if (info.IsSentByAdmin())
        {
            Runtime.Log(
                sendToChat: true,
                message: Runtime.Plugin.Localizer[
                    "match.admin_unpause",
                    Rules.GetChatPrefix(true),
                    info.GetSenderName()
                ]
            );
            Unpause();
        }
    }

    // A friendly pause ends once both teams ask for it.
    private void RequestUnpause(PlayerTeam team)
    {
        if (team.HasRequestedUnpause)
            return;
        team.HasRequestedUnpause = true;
        if (team.Opposition.HasRequestedUnpause)
        {
            Server.PrintToChatAll(
                Runtime.Plugin.Localizer[
                    "match.pause_unpause2",
                    Rules.GetChatPrefix(),
                    team.DisplayName
                ]
            );
            Unpause();
            return;
        }
        Timers.SetEveryChatInterval("FriendlyUnpauseInstructions", () =>
            Server.PrintToChatAll(
                Runtime.Plugin.Localizer[
                    "match.pause_unpause1",
                    Rules.GetChatPrefix(),
                    team.DisplayName,
                    team.Opposition.DisplayName
                ]
            )
        );
    }

    private void Unpause()
    {
        _friendlyPauseTeam = null;
        Rules.ClearUnpauseRequests();
        Timers.Clear("FriendlyUnpauseInstructions");
        Server.ExecuteCommand("mp_unpause_match");
    }

    private static bool IsWaitingForResume() =>
        EntityHelper.GetGameRules()?.MatchWaitingForResume == true;
}
