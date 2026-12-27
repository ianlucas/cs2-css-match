/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Memory.DynamicFunctions;

namespace Match;

public static partial class Natives
{
    public static readonly MemoryFunctionVoid<nint> CCSBotManager_MaintainBotQuota = new(
        GameData.GetSignature("CCSBotManager::MaintainBotQuota")
    );

    public static readonly MemoryFunctionWithReturn<
        nint,
        int,
        int,
        nint,
        int,
        int,
        bool
    > CCSBotManager_BotAddCommand = new(GameData.GetSignature("CCSBotManager::BotAddCommand"));
}
