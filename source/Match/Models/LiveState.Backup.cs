/*---------------------------------------------------------------------------------------------
 *  Copyright (c) Ian Lucas. All rights reserved.
 *  Licensed under the MIT License. See License.txt in the project root for license information.
 *--------------------------------------------------------------------------------------------*/

using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using CounterStrikeSharp.API;
using CounterStrikeSharp.API.Core;
using CounterStrikeSharp.API.Modules.Commands;
using Match.Events;

namespace Match;

public partial class LiveState
{
    private class StatsBackup
    {
        [JsonPropertyName("teams")]
        public Dictionary<int, TeamStats> Teams { get; set; } = [];

        [JsonPropertyName("players")]
        public Dictionary<string, PlayerStats> Players { get; set; } = [];
    }

    private static string? GetStatsBackupFilename(int round) =>
        Rules.GetBackupPrefix() is string prefix ? $"{prefix}_round{round:00}.stats.json" : null;

    private void WriteStatsBackupToDisk(int round)
    {
        var filename = GetStatsBackupFilename(round);
        if (filename == null)
            return;
        try
        {
            var backup = new StatsBackup();
            foreach (var (team, teamStats) in _teamStatsBackup[round])
                backup.Teams[team.Index] = teamStats;
            foreach (var (playerState, playerStats) in _statsBackup[round])
                backup.Players[playerState.Key] = playerStats;
            File.WriteAllText(filename, JsonSerializer.Serialize(backup));
        }
        catch (Exception e)
        {
            Runtime.Log($"Failed to write stats backup {filename}: {e.Message}", force: true);
        }
    }

    private bool TryRestoreStatsFromDisk(int round)
    {
        var filename = GetStatsBackupFilename(round);
        if (filename == null || !File.Exists(filename))
            return false;
        try
        {
            var backup = JsonSerializer.Deserialize<StatsBackup>(File.ReadAllText(filename));
            if (backup == null)
                return false;
            foreach (var team in Rules.Teams)
                if (backup.Teams.TryGetValue(team.Index, out var teamStats))
                    team.Stats = teamStats;
            foreach (var playerState in Rules.GetAllPlayers())
                if (backup.Players.TryGetValue(playerState.Key, out var playerStats))
                    playerState.Stats = playerStats;
            return true;
        }
        catch (Exception e)
        {
            Runtime.Log($"Failed to read stats backup {filename}: {e.Message}", force: true);
            return false;
        }
    }

    private void RestoreStats(int round)
    {
        if (_statsBackup.TryGetValue(round, out var playerSnapshots))
        {
            foreach (var (playerState, playerStats) in playerSnapshots)
                playerState.Stats = playerStats.Clone();
            if (_teamStatsBackup.TryGetValue(round, out var teamSnapshots))
                foreach (var (team, teamStats) in teamSnapshots)
                    team.Stats = teamStats.Clone();
        }
        else if (!TryRestoreStatsFromDisk(round))
            Runtime.Log(
                sendToChat: true,
                force: true,
                message: Runtime.Plugin.Localizer[
                    "match.admin_restore_stats_warning",
                    Rules.GetChatPrefix(true),
                    round
                ]
            );
    }

    private void PrepareForRestore(int roundAsInt)
    {
        foreach (var report in Rules.GetAllPlayers().SelectMany(p => p.DamageReport.Values))
            report.Reset();
        // Because we increment at OnRoundStart.
        Round = roundAsInt - 1;
        _thrownUtilities.Clear();
        _roundKills.Clear();
        _playerDied.Clear();
        _playerKilledOrAssistedOrTradedKill.Clear();
        _playerPlayedRound.Clear();
        _roundClutchingCount.Clear();
        _isTeamClutching.Clear();
        _playerKilledBy.Clear();
        _lastDamageWeapon.Clear();
        _lastHitToken.Clear();
        _lastDamage.Clear();
        _assistCredits.Clear();
        _hadOpeningDuel = false;
        _restoreRound = roundAsInt;
        _isRestoring = true;
    }

    public HookResult OnBackupRestoreLoadFilePre(CCSPlayerController? _, CommandInfo info)
    {
        if (_isRestoring)
            return HookResult.Continue;
        var filename = info.GetArg(1);
        // The game refuses this path, so nothing gets restored.
        if (!Rules.IsGameBackupPathAllowed(filename))
            return HookResult.Continue;
        var path = PathHelper.GetCSGOPath(filename);
        var match = Regex.Match(filename, @"_round(\d+)\.txt$", RegexOptions.IgnoreCase);
        if (match.Success && File.Exists(path))
        {
            Runtime.Log(
                $"Out-of-band backup restore detected ({filename}), restoring stats.",
                force: true
            );
            var round = int.Parse(match.Groups[1].Value);
            PrepareForRestore(round);
            Rules.SendEvent(BackupRestoredEvent.Create(path, roundNumber: round));
        }
        else
            Runtime.Log(
                $"Out-of-band backup restore detected ({filename}), but the round could not be determined. Stats may be desynced.",
                force: true
            );
        return HookResult.Continue;
    }

    public void OnRestoreCommand(CCSPlayerController? player, CommandInfo info)
    {
        if (!info.IsSentByAdmin())
            return;
        if (info.ArgCount != 2)
        {
            player?.PrintToChat(
                Runtime.Plugin.Localizer["match.admin_restore_syntax", Rules.GetChatPrefix(true)]
            );
            return;
        }
        var round = info.GetArg(1).ToLower().Trim().PadLeft(2, '0');
        var filename = $"{Rules.GetBackupPrefix()}_round{round}.txt";
        if (File.Exists(filename) && int.TryParse(round, out var roundAsInt))
        {
            Runtime.Log(
                sendToChat: true,
                message: Runtime.Plugin.Localizer[
                    "match.admin_restore",
                    Rules.GetChatPrefix(true),
                    info.GetSenderName()
                ]
            );
            // Besides a missing file, `mp_backup_restore_load_file` only fails without the
            // `-allow_round_backup_files` launch option, which saving the file also needed.
            PrepareForRestore(roundAsInt);
            Rules.SendEvent(BackupRestoredEvent.Create(filename, roundNumber: roundAsInt));
            Server.ExecuteCommand(
                $"mp_backup_restore_load_file \"{Rules.GetGameBackupPrefix()}_round{round}.txt\""
            );
        }
        else
            player?.PrintToChat(
                Runtime.Plugin.Localizer[
                    "match.admin_restore_error",
                    Rules.GetChatPrefix(true),
                    round
                ]
            );
    }
}
