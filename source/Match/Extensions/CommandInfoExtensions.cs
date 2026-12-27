/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API.Modules.Admin;
using CounterStrikeSharp.API.Modules.Commands;

namespace Match;

public static class CommandInfoExtensions
{
    extension(CommandInfo self)
    {
        // The server console is an admin too.
        public bool IsSentByAdmin()
        {
            return self.CallingPlayer == null
                || AdminManager.PlayerHasPermissions(self.CallingPlayer, "@css/config");
        }

        public string GetSenderName()
        {
            return self.CallingPlayer?.PlayerName ?? "Console";
        }
    }
}
