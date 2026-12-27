/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API.Modules.Utils;

namespace Match;

public class CCSBotManager(nint handle)
{
    public nint Handle { get; set; } = handle;
    public bool IsValid => Handle != nint.Zero;

    // Unlike the bot_add commands, which are queued, this adds the bot right away.
    public bool BotAddCommand(CsTeam team)
    {
        const int anyWeaponType = 12;
        const int defaultDifficulty = 4;
        return Natives.CCSBotManager_BotAddCommand.Invoke(
            Handle,
            (int)team,
            0,
            nint.Zero,
            anyWeaponType,
            defaultDifficulty
        );
    }
}
