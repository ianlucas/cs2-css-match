/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using Match.Events;

namespace Match;

// Waits for players to ready up. In a scrim anyone can take a team and ready up, which puts them in
// the match, while a loaded match has its players defined already.
public class ReadyupWarmupState : ActiveMatchState
{
    public override string Name => "warmup";
    public static readonly List<string> ReadyCmds = ["css_ready", "css_r", "css_pronto"];
    public static readonly List<string> UnreadyCmds = ["css_unready", "css_ur", "css_naopronto"];
    private readonly long _startedAt = TimeHelper.NowSeconds();

    private long ReadyTimeLeft =>
        Math.Max(0, ConVars.ReadyTimeout.Value - (TimeHelper.NowSeconds() - _startedAt));

    // The map can already be over, as a team that doesn't ready up in time forfeits it.
    private static bool CanStart =>
        Rules.MapEndResult == null && !Rules.Teams.Any(t => t.IsSurrendered);

    public override void Load()
    {
        Cstv.Stop();
        Cstv.SetEnabled(ConVars.IsTvRecord.Value);
        if (Rules.ChangeMapIfNeeded())
            return;
        base.Load();
        RegisterListener<Listeners.OnTick>(OnTick);
        HookGameEvent<EventPlayerSpawn>(OnPlayerSpawn);
        HookGameEvent<EventPlayerTeam>(OnPlayerTeam);
        HookGameEvent<EventPlayerDisconnect>(OnPlayerDisconnect);
        RegisterCommand(ReadyCmds, "Mark yourself as ready to start the match.", OnReadyCommand);
        RegisterCommand(UnreadyCmds, "Mark yourself as not ready.", OnUnreadyCommand);
        RegisterCommand(
            ["css_start"],
            "Force start the match, marking all players as ready.",
            OnStartCommand
        );
        Rules.SetStartingSidesForMap();
        Rules.ResetTeamsForMap();
        Timers.SetEveryChatInterval("WarmupInstructions", SendWarmupInstructions);
        Runtime.Log("Executing warm-up commands...");
        EnterWarmup(warmupTime: Rules.IsMatchLoaded ? ConVars.ReadyTimeout.Value : -1);
        if (!Rules.IsMatchLoaded)
            return;
        // Every map of the series has to start in time.
        Timers.SetEverySecond("ReadyTimeoutReminder", SendReadyTimeoutReminder);
        Timers.Set("ReadyTimeout", ConVars.ReadyTimeout.Value, OnReadyTimeout);
        Rules.SetNextLevel(Rules.GetNextMap());
        Rules.EnforceLockedTeams();
        if (Rules.GetCurrentMapIndex() == 0)
            Rules.SendEvent(ReadyForPlayersEvent.Create());
    }

    public void OnTick()
    {
        bool didUpdatePlayers = false;
        foreach (var player in PlayerHelper.GetHumansInTeams())
            if (
                player.SetClan(
                    Runtime.Plugin.Localizer[
                        player.GetState()?.IsReady == true ? "match.ready" : "match.not_ready"
                    ]
                )
            )
                didUpdatePlayers = true;
        if (didUpdatePlayers)
            PlayerHelper.UpdateScoreboard();
    }

    public void SendWarmupInstructions()
    {
        var needed = Rules.GetNeededPlayerCount() - Rules.GetReadyPlayerCount();
        foreach (var player in PlayerHelper.GetHumansInTeams())
        {
            var localize = Runtime.Plugin.Localizer;
            player.PrintToChat(localize["match.commands", Rules.GetChatPrefix()]);
            if (needed > 0)
                player.PrintToChat(localize["match.commands_needed", needed]);
            if (player.GetState()?.IsReady != true)
                player.PrintToChat(localize["match.commands_ready"]);
            player.PrintToChat(localize["match.commands_gg"]);
        }
    }

    public void SendReadyTimeoutReminder()
    {
        var timeLeft = ReadyTimeLeft;
        if (timeLeft == 0 || timeLeft % 30 != 0)
            return;
        var localize = Runtime.Plugin.Localizer;
        var prefix = Rules.GetChatPrefix(stripColors: true);
        var formattedTimeLeft = TimeHelper.FormatMmSs(timeLeft);
        var unreadyTeams = Rules.Teams.Where(t => !t.IsReady).ToList();
        Server.PrintToChatAll(
            unreadyTeams.Count == 1
                ? localize[
                    "match.match_waiting_team",
                    prefix,
                    unreadyTeams[0].DisplayName,
                    formattedTimeLeft
                ]
                : localize["match.match_waiting_players", prefix, formattedTimeLeft]
        );
    }

    public void OnReadyTimeout()
    {
        var unreadyTeams = Rules.Teams.Where(t => !t.IsReady).ToList();
        if (unreadyTeams.Count == 1)
            ForfeitMap(unreadyTeams[0]);
        else
            CancelMap();
    }

    public HookResult OnPlayerTeam(EventPlayerTeam @event, GameEventInfo _)
    {
        LeaveScrim(@event.Userid?.GetState());
        return HookResult.Continue;
    }

    public HookResult OnPlayerDisconnect(EventPlayerDisconnect @event, GameEventInfo _)
    {
        LeaveScrim(@event.Userid?.GetState());
        return HookResult.Continue;
    }

    private static void LeaveScrim(PlayerState? player)
    {
        if (!Rules.IsMatchLoaded)
            player?.LeaveTeam();
    }

    public HookResult OnPlayerSpawn(EventPlayerSpawn @event, GameEventInfo _)
    {
        // This fixes warmup time not matching the actual warmup time when the
        // first player connects.
        if (
            Rules.IsMatchLoaded
            && @event.Userid?.IsBot == false
            && PlayerHelper.GetHumans().Count() == 1
        )
            Server.ExecuteCommand($"mp_warmuptime {Math.Max(1, ReadyTimeLeft)}");
        return HookResult.Continue;
    }

    public void OnReadyCommand(CCSPlayerController? player, CommandInfo _)
    {
        if (player == null || !CanStart)
            return;
        Runtime.Log($"{player.PlayerName} sent !ready.");
        var playerState = player.GetState();
        if (playerState == null && !Rules.IsMatchLoaded)
        {
            var team = Rules.GetTeamByStartingSide(player.Team);
            if (team?.CanAddPlayer() == true)
                playerState = team.AddPlayer(player);
        }
        if (playerState == null)
            return;
        playerState.IsReady = true;
        Rules.SendEvent(TeamReadyStatusChangedEvent.Create(team: playerState.Team));
        if (
            Rules.GetReadyPlayerCount() >= Rules.GetNeededPlayerCount()
            && Rules.Teams.All(t => t.IsReady)
        )
            StartMatch();
    }

    public void OnUnreadyCommand(CCSPlayerController? sender, CommandInfo _)
    {
        var player = sender?.GetState();
        if (player == null)
            return;
        Runtime.Log($"{player.Name} sent !unready.");
        player.IsReady = false;
        Rules.SendEvent(TeamReadyStatusChangedEvent.Create(team: player.Team));
        LeaveScrim(player);
    }

    public void OnStartCommand(CCSPlayerController? _, CommandInfo info)
    {
        if (!info.IsSentByAdmin() || !CanStart)
            return;
        if (!Rules.IsMatchLoaded)
            foreach (var player in PlayerHelper.GetHumansInTeams())
                if (player.GetState() == null)
                    Rules.GetTeamByStartingSide(player.Team)?.AddPlayer(player);
        foreach (var player in Rules.GetAllPlayers())
            player.IsReady = true;
        Runtime.Log(
            sendToChat: true,
            message: Runtime.Plugin.Localizer[
                "match.admin_start",
                Rules.GetChatPrefix(true),
                info.GetSenderName()
            ]
        );
        StartMatch();
    }

    private static void StartMatch()
    {
        if (!Rules.IsMatchLoaded)
            Rules.StartScrim();
        Rules.SetState(
            Rules.GetCurrentMap()?.Sides switch
            {
                null when ConVars.IsKnifeRoundEnabled.Value => new KnifeRoundState(),
                "knife" => new KnifeRoundState(),
                "team1_choice" or "team2_choice" => new KnifeVoteWarmupState(),
                _ => new LiveState(),
            }
        );
    }
}
