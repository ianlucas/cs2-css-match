/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using Match.Events;

namespace Match;

public partial class LiveState : StartedMatchState
{
    public override string Name => "live";
    public static readonly List<string> PauseCmds = ["css_pause", "css_p", "css_pausar"];
    public static readonly List<string> UnpauseCmds = ["css_unpause", "css_up", "css_despausar"];
    public static readonly List<string> SurrenderCmds = ["css_gg", "css_desistir"];
    public long RoundStartedAt = 0;
    public int Round = -1;
    private uint _lastThrownSmokegrenade = 0;
    private long _bombPlantedAt = 0;
    private int? _lastPlantedBombZone = null;
    private readonly Dictionary<uint, ThrownUtility> _thrownUtilities = [];
    private readonly List<CancellationTokenSource> _utilityDetonateTimers = [];

    // When players died while controlling a bot, which their `PlayerPawn` doesn't tell.
    private readonly Dictionary<string, long> _diedWithBotAt = [];

    // smokegrenade_detonate -> inferno_extinguish -> inferno_expire (always called)
    private readonly Dictionary<uint, bool> _didSmokeExtinguishMolotov = [];

    public override void Load()
    {
        Rules.SynchronizeBots();
        base.Load();
        RegisterCommand(SurrenderCmds, "Vote to surrender the match.", OnSurrenderCommand);
        RegisterCommand(PauseCmds, "Request to pause the match.", OnPauseCommand);
        RegisterCommand(UnpauseCmds, "Request to unpause the match.", OnUnpauseCommand);
        RegisterCommand(
            ["css_restore"],
            "Restore match state from backup (available during live match).",
            OnRestoreCommand
        );
        RegisterListener<Listeners.OnTick>(OnTick);
        AddCommandListener("mp_backup_restore_load_file", OnBackupRestoreLoadFilePre);
        HookGameEvent<EventRoundStart>(OnRoundStart);
        HookGameEvent<EventRoundStart>(Stats_OnRoundStart);
        HookGameEvent<EventWeaponFire>(Stats_OnWeaponFire);
        HookGameEvent<EventGrenadeThrown>(OnGrenadeThrown);
        HookGameEvent<EventDecoyStarted>(OnDecoyStarted);
        HookGameEvent<EventHegrenadeDetonate>(OnHegrenadeDetonate);
        HookGameEvent<EventSmokegrenadeDetonate>(OnSmokegrenadeDetonate);
        HookGameEvent<EventInfernoStartburn>(OnInfernoStartburn);
        HookGameEvent<EventInfernoExtinguish>(OnInfernoExtinguish);
        HookGameEvent<EventInfernoExpire>(OnInfernoExpire);
        HookGameEvent<EventFlashbangDetonate>(OnFlashbangDetonate);
        HookGameEvent<EventPlayerBlind>(Stats_OnPlayerBlind);
        RegisterListener<Listeners.OnPlayerTakeDamagePre>(OnPlayerTakeDamagePre);
        RegisterListener<Listeners.OnPlayerTakeDamagePost>(OnPlayerTakeDamagePost);
        HookGameEvent<EventPlayerDeath>(OnPlayerDeath);
        HookGameEvent<EventPlayerDeath>(Stats_OnPlayerDeath);
        HookGameEvent<EventBombPlanted>(Stats_OnBombPlanted);
        HookGameEvent<EventBombDefused>(Stats_OnBombDefused);
        HookGameEvent<EventBombExploded>(OnBombExploded);
        HookGameEvent<EventRoundMvp>(Stats_OnRoundMvp);
        HookGameEvent<EventRoundEnd>(OnRoundEndPre, HookMode.Pre);
        HookGameEvent<EventRoundEnd>(Stats_OnRoundEnd);
        HookGameEvent<EventPlayerDisconnect>(Stats_OnPlayerDisconnect);
        Runtime.Log("Executing live match configuration");
        Rules.SendEvent(GoingLiveEvent.Create());
        Config.ExecLive(
            maxRounds: ConVars.MaxRounds.Value,
            otMaxRounds: ConVars.OtMaxRounds.Value,
            isFriendlyPause: ConVars.IsFriendlyPause.Value,
            backupPath: Rules.GetGameBackupPrefix(),
            restartDelay: Rules.Maps.Count > 1 ? ConVars.TvDelay.Value : -1
        );
        var localize = Runtime.Plugin.Localizer;
        PlayerHelper.PrintToChatAllRepeat(localize["match.live", Rules.GetChatPrefix()]);
        if (Rules.IsOvertimeEnabled)
            Server.PrintToChatAll(localize["match.live_disclaimer", Rules.GetChatPrefix()]);
        Rules.ClearSurrenders();
        // Keeps recording to the same demo if there was a knife round.
        Cstv.Record(Rules.GetDemoFilename());
        PlayerHelper.ClearClans();
    }

    public void OnTick()
    {
        DetectPauseChange();
        if (ConVars.ServerGraphicUrl.Value != "")
            foreach (var player in Rules.GetAllPlayers())
            {
                var deathTime = player.Handle?.PlayerPawn.Value?.DeathTime;
                if (
                    Server.CurrentTime - deathTime < ConVars.ServerGraphicDuration.Value
                    || TimeHelper.Now() - _diedWithBotAt.GetValueOrDefault(player.Key)
                        < ConVars.ServerGraphicDuration.Value * 1000L
                )
                    player.Handle?.PrintToCenterHtml(
                        $"<img src='{ConVars.ServerGraphicUrl.Value}'>"
                    );
            }
    }

    public HookResult OnPlayerDeath(EventPlayerDeath @event, GameEventInfo _)
    {
        var player = @event.Userid;
        if (
            player?.GetControlledPawn() is CCSPlayerPawn pawn
            && pawn.Index != player.PlayerPawn.Value?.Index
            && player.GetState() is PlayerState playerState
        )
            _diedWithBotAt[playerState.Key] = TimeHelper.Now();
        return HookResult.Continue;
    }

    public HookResult OnRoundStart(EventRoundStart @event, GameEventInfo _)
    {
        Round += 1;
        RoundStartedAt = TimeHelper.Now();
        _canSurrender = true;
        foreach (var cts in _utilityDetonateTimers)
            cts.Cancel();
        _utilityDetonateTimers.Clear();
        foreach (var entityId in _thrownUtilities.Keys.ToList())
            SendUtilityDetonatedEvent(entityId);
        _thrownUtilities.Clear();
        _lastThrownSmokegrenade = 0;
        _didSmokeExtinguishMolotov.Clear();
        // The next map starts a round before the state changes.
        if (Rules.MapEndResult == null)
            Rules.SendEvent(RoundStartEvent.Create());
        return HookResult.Continue;
    }

    public HookResult OnGrenadeThrown(EventGrenadeThrown @event, GameEventInfo _)
    {
        var playerState = GetCreditedState(@event.Userid);
        if (playerState != null)
            Rules.SendEvent(GrenadeThrownEvent.Create(playerState, weapon: @event.Weapon));
        return HookResult.Continue;
    }

    public HookResult OnDecoyStarted(EventDecoyStarted @event, GameEventInfo _)
    {
        var playerState = GetThrowerState(@event.Entityid, @event.Userid);
        if (playerState != null)
            Rules.SendEvent(DecoyStartedEvent.Create(playerState, weapon: "weapon_decoy"));
        return HookResult.Continue;
    }

    public HookResult OnHegrenadeDetonate(EventHegrenadeDetonate @event, GameEventInfo _)
    {
        var playerState = GetThrowerState(@event.Entityid, @event.Userid);
        if (playerState != null)
        {
            var entityId = (uint)@event.Entityid;
            _thrownUtilities[entityId] = new(
                Rules.GetRoundNumber(),
                Rules.GetRoundTime(),
                playerState,
                "weapon_hegrenade"
            );
            _utilityDetonateTimers.Add(
                TimeHelper.DelayTicks(4, () => SendUtilityDetonatedEvent(entityId))
            );
        }
        return HookResult.Continue;
    }

    public HookResult OnSmokegrenadeDetonate(EventSmokegrenadeDetonate @event, GameEventInfo _)
    {
        var playerState = GetThrowerState(@event.Entityid, @event.Userid);
        if (playerState != null)
        {
            var entityId = (uint)@event.Entityid;
            _lastThrownSmokegrenade = entityId;
            _thrownUtilities[entityId] = new(
                Rules.GetRoundNumber(),
                Rules.GetRoundTime(),
                playerState,
                "weapon_smokegrenade"
            );
            _utilityDetonateTimers.Add(
                TimeHelper.DelayTicks(32, () => SendUtilityDetonatedEvent(entityId))
            );
        }
        return HookResult.Continue;
    }

    public HookResult OnInfernoStartburn(EventInfernoStartburn @event, GameEventInfo _)
    {
        var entity = Utilities.GetEntityFromIndex<CBaseEntity>(@event.Entityid);
        var playerState = GetThrowerState(@event.Entityid);
        if (entity != null && playerState != null)
            _thrownUtilities[entity.Index] = new(
                Rules.GetRoundNumber(),
                Rules.GetRoundTime(),
                playerState,
                ItemHelper.GetItemDesignerName(entity.As<CInferno>().SourceItemDefIndex)
                == "weapon_incgrenade"
                    ? "weapon_incgrenade"
                    : "weapon_molotov"
            );
        return HookResult.Continue;
    }

    public HookResult OnInfernoExtinguish(EventInfernoExtinguish @event, GameEventInfo _)
    {
        _didSmokeExtinguishMolotov[_lastThrownSmokegrenade] = true;
        return HookResult.Continue;
    }

    public HookResult OnInfernoExpire(EventInfernoExpire @event, GameEventInfo _)
    {
        SendUtilityDetonatedEvent((uint)@event.Entityid);
        return HookResult.Continue;
    }

    public HookResult OnFlashbangDetonate(EventFlashbangDetonate @event, GameEventInfo _)
    {
        var playerState = GetThrowerState(@event.Entityid, @event.Userid);
        if (playerState != null)
        {
            var entityId = (uint)@event.Entityid;
            _thrownUtilities[entityId] = new(
                Rules.GetRoundNumber(),
                Rules.GetRoundTime(),
                playerState,
                "weapon_flashbang"
            );
            _utilityDetonateTimers.Add(
                TimeHelper.DelayTicks(4, () => SendUtilityDetonatedEvent(entityId))
            );
        }
        return HookResult.Continue;
    }

    // The death is handled before `OnPlayerTakeDamagePost`, and has to know who caused it.
    public HookResult OnPlayerTakeDamagePre(CCSPlayerPawn victimPawn, CTakeDamageInfo info)
    {
        var victimState = GetPawnState(victimPawn);
        if (victimState == null)
            return HookResult.Continue;
        var attackerState = GetPawnState(info.Attacker.Value);
        if (attackerState != null)
            _lastDamage[victimState.Key] = (attackerState, Server.TickCount);
        else
            _lastDamage.Remove(victimState.Key);
        return HookResult.Continue;
    }

    public void OnPlayerTakeDamagePost(
        CCSPlayerPawn victimPawn,
        CTakeDamageInfo info,
        CTakeDamageResult result
    )
    {
        if (victimPawn.DesignerName != "player")
            return;
        // This listener wraps CBaseEntity::TakeDamageOld rather than OnTakeDamage_Alive, so it also
        // fires for damage that was never applied.
        if (result.HealthLost <= 0)
            return;
        var attacker = info.Attacker;
        if (attacker.Value?.DesignerName != "player")
            return;
        var victimState = GetPawnState(victimPawn);
        var attackerPawn = attacker.Value?.As<CCSPlayerPawn>();
        var attackerState = GetPawnState(attackerPawn);
        if (victimState == null || attackerState == null)
            return;
        if (attackerPawn?.Controller.Value is { IsValid: true } attackerController)
            _assistCredits[(victimState.Key, attackerController.Index, false)] = attackerState;
        var inflictor = info.Inflictor.Value;
        var weaponDesignerName = info.GetInflictorDesignerName();
        if (inflictor == null || weaponDesignerName == null || weaponDesignerName == "worldent")
            return;
        var damage = result.HealthLost;
        var isFriendlyFire = victimState.Team == attackerState.Team;
        if (
            ItemHelper.IsUtilityDesignerName(weaponDesignerName)
            && _thrownUtilities.TryGetValue(inflictor.Index, out var utility)
        )
        {
            var victim = utility.GetValueOrDefault(victimState.Key, new(victimState));
            if (victimPawn.Health <= 0)
                victim.Killed = true;
            victim.Damage += damage;
            victim.FriendlyFire = isFriendlyFire;
            utility[victimState.Key] = victim;
        }
        if (isFriendlyFire)
            return;
        if (victimState.DamageReport.TryGetValue(attackerState.Key, out var attackerDamageReport))
        {
            attackerDamageReport.From.Value += damage;
            attackerDamageReport.From.Hits += 1;
        }
        if (attackerState.DamageReport.TryGetValue(victimState.Key, out var victimDamageReport))
        {
            victimDamageReport.To.Value += damage;
            victimDamageReport.To.Hits += 1;
        }
        var hitGroup = info.GetHitGroup();
        if (hitGroup == HitGroup_t.HITGROUP_INVALID)
            hitGroup = HitGroup_t.HITGROUP_GENERIC;
        _lastDamageWeapon[victimState.Key] = weaponDesignerName;
        Stats_OnPlayerTakeDamagePost(
            attackerState,
            weaponDesignerName,
            damage,
            hitGroup,
            hitToken: ItemHelper.IsUtilityDesignerName(weaponDesignerName)
                ? (int)inflictor.Index
                : Server.TickCount
        );
    }

    public HookResult OnBombExploded(EventBombExploded _, GameEventInfo __)
    {
        Rules.SendEvent(BombExplodedEvent.Create(_lastPlantedBombZone));
        return HookResult.Continue;
    }

    public HookResult OnRoundEndPre(EventRoundEnd @event, GameEventInfo _)
    {
        if (_isRestoring)
            return HookResult.Continue;
        _canSurrender = false;
        var localize = Runtime.Plugin.Localizer;
        var home = Rules.Teams.First();
        var away = Rules.Teams.Last();
        foreach (var player in PlayerHelper.GetAllPlayers())
            player.PrintToChat(
                localize[
                    "match.round_end_score",
                    Rules.GetChatPrefix(),
                    home.DisplayName,
                    home.Score,
                    away.Score,
                    away.DisplayName
                ]
            );
        foreach (var playerState in Rules.Teams.SelectMany(t => t.Players))
        {
            foreach (var report in playerState.DamageReport.Values)
            {
                playerState.Handle?.PrintToChat(
                    localize[
                        "match.round_end_damage",
                        Rules.GetChatPrefix(),
                        report.To.Value,
                        report.To.Hits,
                        report.From.Value,
                        report.From.Hits,
                        report.Player.Name,
                        report.Player.Handle?.GetHealth() ?? 0
                    ]
                );
                report.Reset();
            }
        }
        return HookResult.Continue;
    }

    public void SendUtilityDetonatedEvent(uint entityId)
    {
        if (!_thrownUtilities.TryGetValue(entityId, out var thrown))
            return;
        switch (thrown.Weapon)
        {
            case "weapon_hegrenade":
                Rules.SendEvent(HEGrenadeDetonatedEvent.Create(thrown));
                break;
            case "weapon_flashbang":
                Rules.SendEvent(FlashbangDetonatedEvent.Create(thrown));
                break;
            case "weapon_molotov":
            case "weapon_incgrenade":
                Rules.SendEvent(MolotovDetonatedEvent.Create(thrown));
                break;
            case "weapon_smokegrenade":
                Rules.SendEvent(
                    SmokeGrenadeDetonatedEvent.Create(
                        thrown.RoundNumber,
                        thrown.RoundTime,
                        thrown.Player,
                        weapon: thrown.Weapon,
                        didExtinguishMolotovs: _didSmokeExtinguishMolotov.ContainsKey(entityId)
                    )
                );
                break;
        }
        _thrownUtilities.Remove(entityId);
    }
}
