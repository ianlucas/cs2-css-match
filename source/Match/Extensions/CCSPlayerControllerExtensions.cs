/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.ValveConstants.Protobuf;

namespace Match;

public static class CCSPlayerControllerExtensions
{
    extension(CCSPlayerController self)
    {
        public bool SetClan(string clan)
        {
            if (self.Clan != clan)
            {
                self.Clan = clan;
                Utilities.SetStateChanged(self, "CCSPlayerController", "m_szClan");
                return true;
            }
            return false;
        }

        // Of their own pawn, even while someone else controls it.
        public int GetHealth()
        {
            return Math.Max(self.PlayerPawn.Value?.Health ?? 0, 0);
        }

        // The pawn of the bot they took over, if any, unlike `PlayerPawn`, which is always their own.
        // Someone dead or spectating may have an observer pawn, which isn't a `CCSPlayerPawn`.
        public CCSPlayerPawn? GetControlledPawn()
        {
            return self.Pawn.Value is { DesignerName: "player" } pawn
                ? pawn.As<CCSPlayerPawn>()
                : null;
        }

        // Whether a player took over this bot, and is still alive with it.
        public bool IsControlledByPlayer()
        {
            return self.PlayerPawn.Value is { LifeState: 0 } pawn
                && pawn.Controller.Value is { IsValid: true } controller
                && controller.Index != self.Index;
        }

        public PlayerState? GetState()
        {
            return Rules.GetPlayerState(self);
        }

        public void Kick(string reason, NetworkDisconnectionReason gameReason)
        {
            Runtime.Log($"Kicking {self.PlayerName}: {reason}");
            self.Disconnect(gameReason);
        }
    }
}
