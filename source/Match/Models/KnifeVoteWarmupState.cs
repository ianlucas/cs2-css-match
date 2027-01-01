/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using Match.Events;

namespace Match;

public class KnifeVoteWarmupState : StartedMatchState
{
    public override string Name => "waiting_for_knife_decision";
    public static readonly List<string> StayCmds = ["css_stay", "css_ficar"];
    public static readonly List<string> SwitchCmds = ["css_switch", "css_trocar"];

    public override void Load()
    {
        base.Load();
        HookGameEvent<EventPlayerTeam>(OnPlayerTeamPre, HookMode.Pre);
        RegisterCommand(
            StayCmds,
            "Vote to stay on the current side after winning the knife round.",
            OnStayCommand
        );
        RegisterCommand(
            SwitchCmds,
            "Vote to switch sides after winning the knife round.",
            OnSwitchCommand
        );
        Timers.SetEveryChatInterval("KnifeVoteInstructions", SendKnifeVoteInstructions);
        Timers.Set("KnifeVoteTimeout", ConVars.KnifeVoteTimeout.Value - 1, OnKnifeVoteTimeout);
        Runtime.Log("Executing knife vote warmup");
        EnterWarmup(warmupTime: ConVars.KnifeVoteTimeout.Value);
        PlayerHelper.ClearClans();
    }

    public HookResult OnPlayerTeamPre(EventPlayerTeam @event, GameEventInfo _)
    {
        return HookResult.Stop;
    }

    public void SendKnifeVoteInstructions()
    {
        var team = Rules.SidePicker;
        var leader = team?.InGameLeader;
        if (team != null && leader != null)
            Server.PrintToChatAll(
                Runtime.Plugin.Localizer[
                    Rules.KnifeRoundWinner != null ? "match.knife_vote" : "match.pick_vote",
                    Rules.GetChatPrefix(),
                    team.DisplayName,
                    leader.Name
                ]
            );
    }

    public void OnStayCommand(CCSPlayerController? player, CommandInfo _) =>
        OnVote(player, KnifeRoundVote.Stay);

    public void OnSwitchCommand(CCSPlayerController? player, CommandInfo _) =>
        OnVote(player, KnifeRoundVote.Switch);

    private static void OnVote(CCSPlayerController? sender, KnifeRoundVote vote)
    {
        // The other team may have forfeited the map already.
        if (Rules.MapEndResult != null || Rules.Teams.Any(t => t.IsSurrendered))
            return;
        // Only the leader of the picking team decides.
        var player = sender?.GetState();
        if (player != null && player == Rules.SidePicker?.InGameLeader)
            ApplyKnifeDecision(vote);
    }

    public void OnKnifeVoteTimeout()
    {
        ApplyKnifeDecision(KnifeRoundVote.None);
    }

    private static void ApplyKnifeDecision(KnifeRoundVote decision)
    {
        Runtime.Log($"Knife round decision: {decision}");
        if (Rules.SidePicker is PlayerTeam picker)
        {
            if (decision != KnifeRoundVote.None)
                AnnounceKnifeDecision(picker, decision);
            if (decision == KnifeRoundVote.Switch)
            {
                Rules.SwapStartingSides();
                EntityHelper.GetGameRules()?.HandleSwapTeams();
            }
            Rules.SendEvent(SidePickedEvent.Create(team: picker));
            if (Rules.KnifeRoundWinner != null)
                Rules.SendEvent(KnifeRoundWonEvent.Create(team: picker, decision));
        }
        Rules.SetState(new LiveState());
    }

    private static void AnnounceKnifeDecision(PlayerTeam picker, KnifeRoundVote decision)
    {
        var localize = Runtime.Plugin.Localizer;
        Server.PrintToChatAll(
            localize[
                "match.knife_decision",
                Rules.GetChatPrefix(),
                picker.DisplayName,
                localize[
                    decision == KnifeRoundVote.Switch
                        ? "match.knife_decision_switch"
                        : "match.knife_decision_stay"
                ]
            ]
        );
    }
}
