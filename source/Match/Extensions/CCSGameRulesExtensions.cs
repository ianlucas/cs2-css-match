/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Utils;

namespace Match;

public static class CCSGameRulesExtensions
{
    extension(CCSGameRules self)
    {
        public bool AreTeamsPlayingSwitchedSides()
        {
            return Natives.CCSGameRules_AreTeamsPlayingSwitchedSides.Invoke(self.Handle);
        }

        public void HandleSwapTeams()
        {
            Natives.CCSGameRules_HandleSwapTeams.Invoke(self.Handle);
        }

        public bool IsLastRoundBeforeHalfTime()
        {
            return Natives.CCSGameRules_IsLastRoundBeforeHalfTime.Invoke(self.Handle);
        }

        public CsTeam DetermineWinnerBySurvival()
        {
            var tHealths = GetAliveHealths(PlayerHelper.GetT());
            var ctHealths = GetAliveHealths(PlayerHelper.GetCT());
            int tAlive = tHealths.Count;
            int tHealth = tHealths.Sum();
            int ctAlive = ctHealths.Count;
            int ctHealth = ctHealths.Sum();
            if (ctAlive != tAlive)
            {
                var winner = ctAlive > tAlive ? CsTeam.CounterTerrorist : CsTeam.Terrorist;
                Runtime.Log(
                    $"Knife round winner determined by alive count: CT={ctAlive}, T={tAlive}, Winner={winner}"
                );
                return winner;
            }
            if (ctHealth != tHealth)
            {
                var winner = ctHealth > tHealth ? CsTeam.CounterTerrorist : CsTeam.Terrorist;
                Runtime.Log(
                    $"Knife round winner determined by health: CT={ctHealth}, T={tHealth}, Winner={winner}"
                );
                return winner;
            }
            var randomWinner = (CsTeam)new Random().Next(2, 4);
            Runtime.Log($"Knife round winner determined randomly: {randomWinner}");
            return randomWinner;

            // Whoever took over a bot counts with its pawn, which must not count for the bot too.
            static List<int> GetAliveHealths(IEnumerable<CCSPlayerController> players) =>
                [
                    .. players
                        .Select(player => player.GetControlledPawn())
                        .OfType<CCSPlayerPawn>()
                        .DistinctBy(pawn => pawn.Index)
                        .Select(pawn => pawn.Health)
                        .Where(health => health > 0),
                ];
        }
    }
}
