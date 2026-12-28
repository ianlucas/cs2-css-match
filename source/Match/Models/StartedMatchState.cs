/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;

namespace Match;

// A match that players already started. A team that everyone left forfeits it.
public abstract class StartedMatchState : ActiveMatchState
{
    private readonly HashSet<PlayerTeam> _forfeitingTeams = [];

    public override void Load()
    {
        base.Load();
        HookGameEvent<EventPlayerConnect>(OnPlayerConnect);
        HookGameEvent<EventPlayerConnectFull>(OnPlayerConnectFull);
        HookGameEvent<EventPlayerDisconnect>(OnPlayerDisconnect);
        CheckAbandonedTeams();
    }

    public HookResult OnPlayerConnect(EventPlayerConnect @event, GameEventInfo _)
    {
        OnPlayerConnected(@event.Userid);
        return HookResult.Continue;
    }

    public HookResult OnPlayerConnectFull(EventPlayerConnectFull @event, GameEventInfo _)
    {
        OnPlayerConnected(@event.Userid);
        return HookResult.Continue;
    }

    private void OnPlayerConnected(CCSPlayerController? player)
    {
        if (player?.IsBot == true)
            Rules.SynchronizeBots();
        CheckAbandonedTeams();
    }

    public HookResult OnPlayerDisconnect(EventPlayerDisconnect _, GameEventInfo __)
    {
        CheckAbandonedTeams();
        return HookResult.Continue;
    }

    private void CheckAbandonedTeams()
    {
        if (!ConVars.IsForfeitEnabled.Value || Rules.MapEndResult != null)
            return;
        foreach (var team in Rules.Teams)
            if (!team.IsAbandoned)
                CancelForfeit(team);
            else if (_forfeitingTeams.Add(team))
                StartForfeit(team);
    }

    private void StartForfeit(PlayerTeam team)
    {
        // The countdown goes on when the match moves from the knife round to going live.
        var now = TimeHelper.NowSeconds();
        if (team.ForfeitsAt == null)
        {
            team.ForfeitsAt = now + ConVars.ForfeitTimeout.Value;
            Runtime.Log($"Forfeit started: team={team.Index}");
            Server.PrintToChatAll(
                Runtime.Plugin.Localizer[
                    "match.forfeit_start",
                    Rules.GetChatPrefix(true),
                    team.DisplayName,
                    ConVars.ForfeitTimeout.Value
                ]
            );
        }
        Timers.Set(GetForfeitTimerName(team), Math.Max(1, team.ForfeitsAt.Value - now), () =>
            OnForfeitTimeout(team)
        );
    }

    private void CancelForfeit(PlayerTeam team)
    {
        team.ForfeitsAt = null;
        if (!_forfeitingTeams.Remove(team))
            return;
        Timers.Clear(GetForfeitTimerName(team));
        Runtime.Log($"Forfeit cancelled: team={team.Index}");
    }

    private void OnForfeitTimeout(PlayerTeam team)
    {
        if (!team.IsAbandoned)
        {
            CancelForfeit(team);
            return;
        }
        // Ending a round that is already over would count it twice.
        if (EntityHelper.GetGameRules()?.RoundWinStatus > 0)
        {
            Timers.Set(GetForfeitTimerName(team), 1, () => OnForfeitTimeout(team));
            return;
        }
        if (team.Opposition.IsAbandoned)
            CancelMap();
        else
            ForfeitMap(team);
    }

    private static string GetForfeitTimerName(PlayerTeam team) => $"ForfeitTimeout_{team.Index}";
}
