/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Events;

namespace Match;

public partial class Match : BasePlugin
{
    public override string ModuleAuthor => "Ian Lucas";
    public override string ModuleDescription => "A CounterStrikeSharp plugin for managing matches";
    public override string ModuleName => "Match";
    public override string ModuleVersion => "1.0.0";

    // Set until the first tick of a map, when its configs were already executed.
    private bool _isMapStarting = true;
    private bool _didKickBots = false;
    private string _mode = ConVars.Mode.Value;

    public override void Load(bool hotReload)
    {
        Runtime.Initialize(this);
        ConVars.Initialize(this);
        Cstv.Initialize();
        RegisterListener<Listeners.OnMapStart>(OnMapStart);
        RegisterListener<Listeners.OnTick>(OnTick);
        RegisterListener<Listeners.OnClientAuthorized>(OnClientAuthorized);
        RegisterListener<Listeners.OnClientDisconnect>(OnClientDisconnect);
        // The states react to these events too, after the players are updated.
        RegisterEventHandler<EventPlayerConnectFull>(OnPlayerConnectFull, HookMode.Pre);
        RegisterEventHandler<EventPlayerDisconnect>(OnPlayerDisconnect, HookMode.Pre);
        RegisterEventHandler<EventPlayerChat>(OnPlayerChat);
        Natives.CCSPlayerController_ChangeTeam.Hook(OnChangeTeamPre, HookMode.Pre);
        Natives.CCSBotManager_MaintainBotQuota.Hook(OnMaintainBotQuotaPre, HookMode.Pre);
        ConVars.IsBots.ValueChanged += (_, _) => OnBotsChanged();
        ConVars.Mode.ValueChanged += (_, _) => OnModeChanged();
        ConVars.IsReservedKickIdle.ValueChanged += (_, _) => OnReservedKickIdleChanged();
        Directory.CreateDirectory(PathHelper.GetConfigPath());
    }

    public override void Unload(bool hotReload)
    {
        Natives.CCSPlayerController_ChangeTeam.Unhook(OnChangeTeamPre, HookMode.Pre);
        Natives.CCSBotManager_MaintainBotQuota.Unhook(OnMaintainBotQuotaPre, HookMode.Pre);
        Rules.State.Unload();
        Cstv.Shutdown();
    }
}
