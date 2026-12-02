using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using Unbroken.LaunchBox.Plugins;
using Unbroken.LaunchBox.Plugins.Data;

namespace LaunchBoxSyncPlugin
{
    public class CustomFieldConfig
    {
        public string? name { get; set; }
        public string? value { get; set; }
    }

    public class MetadataEntry
    {
        public string? platform_id { get; set; }
        public string? platform_name { get; set; }
        public string? source_id { get; set; }
        public string? source_name { get; set; }
        public string? game_id { get; set; }
        public string? game_name { get; set; }
        public string? metadata_dir { get; set; }
        public string? metadata_source { get; set; }
        public string? metadata_id { get; set; }
        public string? title { get; set; }
        public string? release_date { get; set; }
        public string? release_type { get; set; }
        public string? description { get; set; }
        public List<string>? developers { get; set; }
        public List<string>? publishers { get; set; }
        public List<string>? regions { get; set; }
        public List<string>? genres { get; set; }
        public List<string>? play_modes { get; set; }
        public List<string>? features { get; set; }
        public List<string>? tags { get; set; }
        public int? max_players { get; set; }
        public List<string>? age_ratings { get; set; }
        public List<string>? series { get; set; }
        public int? critic_score { get; set; }
        public int? community_score { get; set; }
        public string? video_url { get; set; }
        public Dictionary<string, string>? links { get; set; }
        public Dictionary<string, string>? field_sources { get; set; }
        public string? added_at { get; set; }
        public string? updated_at { get; set; }
    }

    public class MediaEntry
    {
        public string? platform_id { get; set; }
        public string? platform_name { get; set; }
        public string? source_id { get; set; }
        public string? source_name { get; set; }
        public string? game_id { get; set; }
        public string? game_name { get; set; }
        public string? media_dir { get; set; }
        public string? media_source { get; set; }
        public string? media_id { get; set; }
        public string? manual_path { get; set; }
        public string? music_path { get; set; }
        public Dictionary<string, string>? image_paths { get; set; }
        public Dictionary<string, string>? video_paths { get; set; }
        public Dictionary<string, JsonElement>? asset_sources { get; set; }
        public string? added_at { get; set; }
        public string? updated_at { get; set; }
    }

    public class ManifestEntry
    {
        public string? global_id { get; set; }
        public string? platform_id { get; set; }
        public string? platform_name { get; set; }
        public string? source_id { get; set; }
        public string? source_name { get; set; }
        public string? game_id { get; set; }
        public string? game_name { get; set; }
        public string? game_folder { get; set; }
        public string? game_dir { get; set; }
        public string? game_version { get; set; }
        public string? application_path { get; set; }
        public string? application_arguments { get; set; }
        public string? config_app_path { get; set; }
        public string? config_app_arguments { get; set; }
        public bool? is_installed { get; set; }
        public bool? is_favorite { get; set; }
        public bool? is_broken { get; set; }
        public bool? is_portable { get; set; }
        public bool? is_hidden { get; set; }
        public bool? use_dosbox { get; set; }
        public string? dosbox_config_path { get; set; }
        public string? dosbox_version_path { get; set; }
        public long? install_size_bytes { get; set; }
        public string? status { get; set; }
        public string? progress { get; set; }
        public string? metadata_source { get; set; }
        public string? metadata_id { get; set; }
        public string? media_source { get; set; }
        public string? media_id { get; set; }
        public MetadataEntry? metadata { get; set; }
        public MediaEntry? media { get; set; }
        public List<CustomFieldConfig>? custom_fields { get; set; }
        public List<AddlAppConfig>? addl_apps { get; set; }
        public Dictionary<string, JsonElement>? extras { get; set; }
        public string? added_at { get; set; }
        public string? updated_at { get; set; }
    }

    public class AddlAppConfig
    {
        public string? app_name { get; set; }
        public string? app_path { get; set; }
        public string? app_arguments { get; set; }
        public bool? auto_run_after { get; set; }
        public bool? auto_run_before { get; set; }
        public bool? wait_for_exit { get; set; }
        public int? priority { get; set; }
    }

    public sealed class SyncResult
    {
        public int Processed { get; set; }
        public int Added { get; set; }
        public int Updated { get; set; }
        public int Skipped { get; set; }
        public List<string> Logs { get; } = new List<string>();
        public List<string> Errors { get; } = new List<string>();

        internal void Merge(SyncResult other)
        {
            Processed += other.Processed;
            Added += other.Added;
            Updated += other.Updated;
            Skipped += other.Skipped;
            Logs.AddRange(other.Logs);
            Errors.AddRange(other.Errors);
        }
    }

    public static class SyncEngine
    {
        private sealed record SelectedGameSnapshot(
            IGame Game,
            string? GameId,
            string? Title,
            string? Source,
            string? CustomGameId,
            string? CustomSourceId,
            string? CustomPlatformId);

        private sealed record PendingSourceMatch(
            string GameId,
            ManifestEntry Entry,
            IGame? MatchedGame,
            string? ExistingGameId);

        private sealed record PendingSelectedMatch(
            IGame Game,
            string ResolvedGameId,
            ManifestEntry Entry,
            SourceConfig SourceConfig,
            string? GameId);

        private static readonly SemaphoreSlim SyncGate = new SemaphoreSlim(1, 1);

        public static bool IsSyncBusy => SyncGate.CurrentCount == 0;

        private static readonly Dictionary<string, string> SourceDisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "amazon", "Amazon Games" },
            { "depot", "Depot" },
            { "epic", "Epic Games" },
            { "gog", "GOG.com" },
            { "gog_games", "GOG-games.to" },
            { "grabbed", "Grabbed" },
            { "local", "Local" },
            { "steam", "Steam" },
            { "xbox", "Xbox" },
            { "exodos", "eXoDOS" },
            { "exowin3x", "eXoWin3x" },
            { "exowin9x", "eXoWin9x" },
            { "exoappleiigs", "eXoAppleIIGS" },
            { "exoscummvm", "eXoScummVM" },
            { "exodreamm", "eXoDREAMM" }
        };

        private static readonly Dictionary<string, string> PlatformDisplayNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            { "windows", "Windows" },
            { "ms-dos", "MS-DOS" },
            { "apple_iigs", "Apple IIGS" },
            { "scummvm", "ScummVM" }
        };

        internal static T RunExclusive<T>(Func<T> action, CancellationToken token = default)
        {
            SyncGate.Wait(token);
            try
            {
                return action();
            }
            finally
            {
                SyncGate.Release();
            }
        }

        internal static void InvokeOnUiThread(Action action)
        {
            var dispatcher = System.Windows.Application.Current?.Dispatcher;
            if (dispatcher != null && !dispatcher.CheckAccess())
            {
                dispatcher.Invoke(action);
                return;
            }
            action();
        }

        private static T RunOnUiThread<T>(Func<T> func, Action<Action> uiDispatcher)
        {
            T result = default!;
            uiDispatcher(() => result = func());
            return result;
        }

        internal static string ResolveSourceName(ManifestEntry entry, SourceConfig? sourceConfig = null)
        {
            if (!string.IsNullOrWhiteSpace(entry.source_name))
                return entry.source_name.Trim();
            if (!string.IsNullOrWhiteSpace(sourceConfig?.SourceName))
                return sourceConfig.SourceName.Trim();
            if (!string.IsNullOrWhiteSpace(entry.source_id))
            {
                var key = entry.source_id.Trim();
                return SourceDisplayNames.TryGetValue(key, out var display) ? display : key;
            }
            if (!string.IsNullOrWhiteSpace(sourceConfig?.SourceId))
            {
                var key = sourceConfig.SourceId.Trim();
                return SourceDisplayNames.TryGetValue(key, out var display) ? display : key;
            }
            return string.Empty;
        }

        internal static string ResolvePlatformName(ManifestEntry entry, SourceConfig? sourceConfig = null)
        {
            if (!string.IsNullOrWhiteSpace(entry.platform_name))
                return entry.platform_name.Trim();
            if (!string.IsNullOrWhiteSpace(sourceConfig?.PlatformName))
                return sourceConfig.PlatformName.Trim();
            if (!string.IsNullOrWhiteSpace(entry.platform_id))
            {
                var key = entry.platform_id.Trim();
                return PlatformDisplayNames.TryGetValue(key, out var display) ? display : key;
            }
            if (!string.IsNullOrWhiteSpace(sourceConfig?.PlatformId))
            {
                var key = sourceConfig.PlatformId.Trim();
                return PlatformDisplayNames.TryGetValue(key, out var display) ? display : key;
            }
            return string.Empty;
        }

        internal static string ResolveSourceId(ManifestEntry entry, SourceConfig? sourceConfig = null)
        {
            if (!string.IsNullOrWhiteSpace(entry.source_id))
                return entry.source_id.Trim();
            if (!string.IsNullOrWhiteSpace(sourceConfig?.SourceId))
                return sourceConfig.SourceId.Trim();
            return string.Empty;
        }

        internal static string ResolvePlatformId(ManifestEntry entry, SourceConfig? sourceConfig = null)
        {
            if (!string.IsNullOrWhiteSpace(entry.platform_id))
                return entry.platform_id.Trim();
            if (!string.IsNullOrWhiteSpace(sourceConfig?.PlatformId))
                return sourceConfig.PlatformId.Trim();
            return string.Empty;
        }

        public static void SyncAll(List<SourceConfig> sources, IProgress<string>? progress = null, CancellationToken token = default)
        {
            SyncAllWithResult(sources, true, true, progress, token);
        }

        public static void SyncAll(
            List<SourceConfig> sources,
            bool syncGames,
            bool syncMedia,
            IProgress<string>? progress = null,
            CancellationToken token = default)
        {
            SyncAllWithResult(sources, syncGames, syncMedia, progress, token);
        }

        public static SyncResult SyncAllWithResult(
            List<SourceConfig> sources,
            bool syncGames = true,
            bool syncMedia = true,
            IProgress<string>? progress = null,
            CancellationToken token = default)
        {
            return SyncAllWithResult(
                sources,
                syncGames,
                syncMedia,
                progress,
                token,
                PluginHelper.DataManager,
                () => PluginHelper.LaunchBoxMainViewModel?.RefreshData(),
                InvokeOnUiThread,
                null);
        }

        internal static SyncResult SyncAllWithResult(
            List<SourceConfig> sources,
            bool syncGames,
            bool syncMedia,
            IProgress<string>? progress,
            CancellationToken token,
            IDataManager dataManager,
            Action? refreshData,
            Action<Action> uiDispatcher,
            string? mediaRootOverride = null)
        {
            token.ThrowIfCancellationRequested();
            return RunExclusive(() =>
            {
                var combined = new SyncResult();
                foreach (var source in sources)
                {
                    token.ThrowIfCancellationRequested();
                    var res = SyncSourceCore(
                        source,
                        syncGames,
                        syncMedia,
                        progress,
                        token,
                        dataManager,
                        refreshData,
                        uiDispatcher,
                        mediaRootOverride,
                        targetGameId: null);
                    combined.Merge(res);
                }
                return combined;
            }, token);
        }

        public static void SyncSource(SourceConfig source, bool syncGames = true, bool syncMedia = true, IProgress<string>? progress = null, CancellationToken token = default)
        {
            SyncSourceWithResult(
                source,
                syncGames,
                syncMedia,
                progress,
                token,
                PluginHelper.DataManager,
                () => PluginHelper.LaunchBoxMainViewModel?.RefreshData(),
                InvokeOnUiThread,
                null);
        }

        internal static void SyncSource(
            SourceConfig source,
            bool syncGames,
            bool syncMedia,
            IProgress<string>? progress,
            CancellationToken token,
            IDataManager dataManager,
            Action? refreshData,
            Action<Action> uiDispatcher,
            string? mediaRootOverride = null)
        {
            SyncSourceWithResult(
                source,
                syncGames,
                syncMedia,
                progress,
                token,
                dataManager,
                refreshData,
                uiDispatcher,
                mediaRootOverride);
        }

        internal static SyncResult SyncSourceWithResult(
            SourceConfig source,
            bool syncGames,
            bool syncMedia,
            IProgress<string>? progress,
            CancellationToken token,
            IDataManager dataManager,
            Action? refreshData,
            Action<Action> uiDispatcher,
            string? mediaRootOverride = null,
            string? targetGameId = null)
        {
            token.ThrowIfCancellationRequested();
            return RunExclusive(() => SyncSourceCore(
                source,
                syncGames,
                syncMedia,
                progress,
                token,
                dataManager,
                refreshData,
                uiDispatcher,
                mediaRootOverride,
                targetGameId), token);
        }

        private static SyncResult SyncSourceCore(
            SourceConfig source,
            bool syncGames,
            bool syncMedia,
            IProgress<string>? progress,
            CancellationToken token,
            IDataManager dataManager,
            Action? refreshData,
            Action<Action> uiDispatcher,
            string? mediaRootOverride,
            string? targetGameId)
        {
            var result = new SyncResult();
            if (string.IsNullOrEmpty(source.ManifestPath) || !File.Exists(source.ManifestPath))
            {
                var msg = $"Manifest file not found: {source.ManifestPath}";
                result.Errors.Add(msg);
                result.Logs.Add(msg);
                return result;
            }

            token.ThrowIfCancellationRequested();
            var manifest = LoadManifest(source.ManifestPath);
            if (manifest.Count == 0)
            {
                var msg = $"Manifest is empty: {source.ManifestPath}";
                result.Logs.Add(msg);
                return result;
            }

            IEnumerable<KeyValuePair<string, ManifestEntry>> targetItems = manifest;
            if (!string.IsNullOrWhiteSpace(targetGameId))
            {
                var needle = targetGameId.Trim();
                var filtered = manifest.Where(kvp =>
                {
                    var entryId = !string.IsNullOrWhiteSpace(kvp.Value.game_id) ? kvp.Value.game_id! : kvp.Key;
                    return string.Equals(kvp.Key, needle, StringComparison.OrdinalIgnoreCase) ||
                           string.Equals(entryId, needle, StringComparison.OrdinalIgnoreCase);
                }).ToList();

                if (filtered.Count == 0)
                {
                    var notFoundMsg = $"Game ID '{needle}' was not found in manifest '{source.ManifestName}'.";
                    result.Errors.Add(notFoundMsg);
                    result.Logs.Add(notFoundMsg);
                    return result;
                }
                targetItems = filtered;
            }

            return SyncEntriesCore(
                targetItems.ToList(),
                source,
                syncGames,
                syncMedia,
                progress,
                token,
                dataManager,
                refreshData,
                uiDispatcher,
                mediaRootOverride);
        }

        private static SyncResult SyncEntriesCore(
            List<KeyValuePair<string, ManifestEntry>> entries,
            SourceConfig? source,
            bool syncGames,
            bool syncMedia,
            IProgress<string>? progress,
            CancellationToken token,
            IDataManager dataManager,
            Action? refreshData,
            Action<Action> uiDispatcher,
            string? mediaRootOverride)
        {
            var result = new SyncResult();
            if (entries.Count == 0) return result;

            void ReportLog(string message)
            {
                result.Logs.Add(message);
                progress?.Report(message);
            }

            var uniqueSources = entries
                .Select(kvp => ResolveSourceName(kvp.Value, source))
                .Where(s => !string.IsNullOrEmpty(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            var pendingMatches = RunOnUiThread(() =>
            {
                token.ThrowIfCancellationRequested();
                var allGames = (dataManager.GetAllGames() ?? Array.Empty<IGame>()).ToList();
                var sourceGames = uniqueSources.Count > 0
                    ? allGames.Where(g => !string.IsNullOrEmpty(g.Source) && uniqueSources.Contains(g.Source)).ToList()
                    : allGames;

                var list = new List<PendingSourceMatch>(entries.Count);
                foreach (var manifestKvp in entries)
                {
                    token.ThrowIfCancellationRequested();
                    var entry = manifestKvp.Value;
                    var gameId = !string.IsNullOrWhiteSpace(entry.game_id) ? entry.game_id! : manifestKvp.Key;
                    var matchedGame = MatchGame(gameId, entry, allGames, sourceGames);
                    list.Add(new PendingSourceMatch(gameId, entry, matchedGame, matchedGame?.Id));
                }
                return list;
            }, uiDispatcher);

            int total = pendingMatches.Count;
            int count = 0;

            if (syncMedia)
            {
                foreach (var item in pendingMatches)
                {
                    token.ThrowIfCancellationRequested();
                    count++;
                    if (count % 10 == 0 || count == total || count == 1)
                    {
                        ReportLog($"Scanning {item.Entry.game_name} ({count}/{total})...");
                    }
                    if (!string.IsNullOrEmpty(item.ExistingGameId))
                    {
                        CopyGameMedia(item.ExistingGameId, item.Entry, mediaRootOverride, source);
                    }
                }
            }
            else
            {
                ReportLog($"Updating {total} games...");
            }

            if (syncGames)
            {
                token.ThrowIfCancellationRequested();

                var commitSummary = RunOnUiThread(() =>
                {
                    token.ThrowIfCancellationRequested();
                    var addedTargets = new List<(string GameId, ManifestEntry Entry)>();
                    int addedCount = 0;
                    int updatedCount = 0;
                    int skippedCount = 0;

                    foreach (var item in pendingMatches)
                    {
                        var targetGame = item.MatchedGame;
                        bool isNew = false;

                        if (targetGame == null)
                        {
                            targetGame = dataManager.AddNewGame(item.Entry.game_name ?? string.Empty);
                            isNew = true;
                        }

                        if (targetGame != null)
                        {
                            UpdateGameData(targetGame, item.GameId, item.Entry, source);
                            if (isNew)
                            {
                                addedCount++;
                                if (!string.IsNullOrEmpty(targetGame.Id))
                                {
                                    addedTargets.Add((targetGame.Id, item.Entry));
                                }
                            }
                            else
                            {
                                updatedCount++;
                            }
                        }
                        else
                        {
                            skippedCount++;
                        }
                    }

                    dataManager.Save();
                    return (addedTargets, addedCount, updatedCount, skippedCount);
                }, uiDispatcher);

                result.Added = commitSummary.addedCount;
                result.Updated = commitSummary.updatedCount;
                result.Skipped = commitSummary.skippedCount;

                if (syncMedia && commitSummary.addedTargets.Count > 0)
                {
                    foreach (var (newGameId, entry) in commitSummary.addedTargets)
                    {
                        token.ThrowIfCancellationRequested();
                        CopyGameMedia(newGameId, entry, mediaRootOverride, source);
                    }
                }
            }

            result.Processed = total;
            if (syncGames || syncMedia)
            {
                uiDispatcher(() => refreshData?.Invoke());
                ReportLog($"Synced {result.Processed} game(s) (added: {result.Added}, updated: {result.Updated}).");
            }

            return result;
        }

        public static void SyncSelectedGames(IGame[] selectedGames, List<SourceConfig> sources, bool syncGames = true, bool syncMedia = true, IProgress<string>? progress = null, CancellationToken token = default)
        {
            SyncSelectedGames(
                selectedGames,
                sources,
                syncGames,
                syncMedia,
                progress,
                token,
                PluginHelper.DataManager,
                () => PluginHelper.LaunchBoxMainViewModel?.RefreshData(),
                InvokeOnUiThread,
                null);
        }

        internal static void SyncSelectedGames(
            IGame[] selectedGames,
            List<SourceConfig> sources,
            bool syncGames,
            bool syncMedia,
            IProgress<string>? progress,
            CancellationToken token,
            IDataManager dataManager,
            Action? refreshData,
            Action<Action> uiDispatcher,
            string? mediaRootOverride = null)
        {
            if (selectedGames == null || selectedGames.Length == 0) return;
            token.ThrowIfCancellationRequested();

            RunExclusive(() =>
            {
                SyncSelectedGamesCore(
                    selectedGames,
                    sources,
                    syncGames,
                    syncMedia,
                    progress,
                    token,
                    dataManager,
                    refreshData,
                    uiDispatcher,
                    mediaRootOverride);
                return true;
            }, token);
        }

        private static void SyncSelectedGamesCore(
            IGame[] selectedGames,
            List<SourceConfig> sources,
            bool syncGames,
            bool syncMedia,
            IProgress<string>? progress,
            CancellationToken token,
            IDataManager dataManager,
            Action? refreshData,
            Action<Action> uiDispatcher,
            string? mediaRootOverride)
        {
            var manifests = new List<(SourceConfig Source, Dictionary<string, ManifestEntry> Entries)>();
            foreach (var s in sources)
            {
                token.ThrowIfCancellationRequested();
                if (!string.IsNullOrEmpty(s.ManifestPath) && File.Exists(s.ManifestPath))
                {
                    manifests.Add((s, LoadManifest(s.ManifestPath)));
                }
            }

            if (manifests.Count == 0) return;

            var snapshots = RunOnUiThread(() =>
            {
                token.ThrowIfCancellationRequested();
                var list = new List<SelectedGameSnapshot>(selectedGames.Length);
                foreach (var game in selectedGames)
                {
                    var customFields = game.GetAllCustomFields() ?? Array.Empty<ICustomField>();
                    var gameIdField = customFields.FirstOrDefault(cf => string.Equals(cf.Name, "Game ID", StringComparison.OrdinalIgnoreCase));
                    var sourceIdField = customFields.FirstOrDefault(cf => string.Equals(cf.Name, "Source ID", StringComparison.OrdinalIgnoreCase));
                    var platformIdField = customFields.FirstOrDefault(cf => string.Equals(cf.Name, "Platform ID", StringComparison.OrdinalIgnoreCase));
                    list.Add(new SelectedGameSnapshot(
                        game,
                        game.Id,
                        game.Title,
                        game.Source,
                        gameIdField?.Value,
                        sourceIdField?.Value,
                        platformIdField?.Value));
                }
                return list;
            }, uiDispatcher);

            var pendingMatches = new List<PendingSelectedMatch>();
            int total = snapshots.Count;
            int count = 0;

            foreach (var snap in snapshots)
            {
                token.ThrowIfCancellationRequested();
                count++;
                if (count % 10 == 0 || count == total || count == 1)
                {
                    progress?.Report($"Scanning {snap.Title} ({count}/{total})...");
                }

                if (!TryFindManifestMatch(snap, manifests, out var matchedSource, out var match) || matchedSource == null)
                {
                    continue;
                }

                var entry = match.Value;
                var resolvedGameId = !string.IsNullOrWhiteSpace(entry.game_id) ? entry.game_id! : match.Key;

                if (syncMedia && !string.IsNullOrEmpty(snap.GameId))
                {
                    CopyGameMedia(snap.GameId, entry, mediaRootOverride, matchedSource);
                }

                pendingMatches.Add(new PendingSelectedMatch(snap.Game, resolvedGameId, entry, matchedSource, snap.GameId));
            }

            if (pendingMatches.Count == 0) return;

            if (syncGames)
            {
                token.ThrowIfCancellationRequested();
                uiDispatcher(() =>
                {
                    token.ThrowIfCancellationRequested();
                    foreach (var item in pendingMatches)
                    {
                        UpdateGameData(item.Game, item.ResolvedGameId, item.Entry, item.SourceConfig);
                    }
                    dataManager.Save();
                    refreshData?.Invoke();
                });
            }
            else if (syncMedia)
            {
                uiDispatcher(() => refreshData?.Invoke());
            }
        }

        private static bool TryFindManifestMatch(
            SelectedGameSnapshot snap,
            List<(SourceConfig Source, Dictionary<string, ManifestEntry> Entries)> manifests,
            out SourceConfig? matchedSource,
            out KeyValuePair<string, ManifestEntry> match)
        {
            matchedSource = null;
            match = default;

            foreach (var (sourceCfg, manifest) in manifests)
            {
                if (!string.IsNullOrEmpty(snap.GameId))
                {
                    var byGlobalId = manifest.FirstOrDefault(m =>
                        !string.IsNullOrEmpty(m.Value.global_id) &&
                        string.Equals(m.Value.global_id, snap.GameId, StringComparison.OrdinalIgnoreCase));
                    if (byGlobalId.Key != null)
                    {
                        matchedSource = sourceCfg;
                        match = byGlobalId;
                        return true;
                    }
                }

                if (!string.IsNullOrEmpty(snap.CustomGameId))
                {
                    var byGameId = manifest.FirstOrDefault(m =>
                    {
                        var entryId = !string.IsNullOrWhiteSpace(m.Value.game_id) ? m.Value.game_id : m.Key;
                        if (!string.Equals(entryId, snap.CustomGameId, StringComparison.OrdinalIgnoreCase))
                            return false;
                        if (!string.IsNullOrEmpty(snap.CustomPlatformId))
                        {
                            var entryPlatformId = ResolvePlatformId(m.Value, sourceCfg);
                            if (!string.IsNullOrEmpty(entryPlatformId) && !string.Equals(entryPlatformId, snap.CustomPlatformId, StringComparison.OrdinalIgnoreCase))
                                return false;
                        }
                        if (!string.IsNullOrEmpty(snap.CustomSourceId))
                        {
                            var entrySourceId = ResolveSourceId(m.Value, sourceCfg);
                            if (!string.IsNullOrEmpty(entrySourceId))
                                return string.Equals(entrySourceId, snap.CustomSourceId, StringComparison.OrdinalIgnoreCase);
                        }
                        if (!string.IsNullOrEmpty(snap.Source))
                        {
                            var resolved = ResolveSourceName(m.Value, sourceCfg);
                            if (!string.IsNullOrEmpty(resolved))
                                return string.Equals(resolved, snap.Source, StringComparison.OrdinalIgnoreCase);
                        }
                        return true;
                    });
                    if (byGameId.Key != null)
                    {
                        matchedSource = sourceCfg;
                        match = byGameId;
                        return true;
                    }
                }

                if (!string.IsNullOrEmpty(snap.Title) && !string.IsNullOrEmpty(snap.Source))
                {
                    var titleMatch = manifest.FirstOrDefault(m =>
                        string.Equals(ResolveSourceName(m.Value, sourceCfg), snap.Source, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(m.Value.game_name, snap.Title, StringComparison.OrdinalIgnoreCase));
                    if (titleMatch.Key != null)
                    {
                        matchedSource = sourceCfg;
                        match = titleMatch;
                        return true;
                    }
                }
            }

            return false;
        }

        private static void UpsertCustomField(IGame game, string name, string value)
        {
            if (string.IsNullOrEmpty(name)) return;
            var customFields = game.GetAllCustomFields() ?? Array.Empty<ICustomField>();
            var matchedField = customFields.FirstOrDefault(cf => string.Equals(cf.Name, name, StringComparison.OrdinalIgnoreCase));
            if (matchedField == null)
            {
                matchedField = game.AddNewCustomField();
                matchedField.Name = name;
            }
            matchedField.Value = value ?? string.Empty;
        }

        internal static string JoinMetadataList(List<string>? items)
        {
            if (items == null || items.Count == 0)
                return string.Empty;
            return string.Join("; ", items.Where(item => !string.IsNullOrWhiteSpace(item)).Select(item => item.Trim()));
        }

        internal static string? PickAgeRating(List<string>? ratings)
        {
            if (ratings == null || ratings.Count == 0)
                return null;
            var cleaned = ratings.Where(r => !string.IsNullOrWhiteSpace(r)).Select(r => r.Trim()).ToList();
            if (cleaned.Count == 0)
                return null;
            return cleaned.FirstOrDefault(r => r.IndexOf("ESRB", StringComparison.OrdinalIgnoreCase) >= 0) ?? cleaned[0];
        }

        internal static bool TryParseReleaseDate(string? value, out DateTime releaseDate)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                releaseDate = default;
                return false;
            }
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out releaseDate);
        }

        internal static void UpdateGameData(IGame game, string gameId, ManifestEntry entry, SourceConfig? sourceConfig = null)
        {
            if (!string.IsNullOrEmpty(entry.game_name))
            {
                game.Title = entry.game_name;
            }

            var resolvedSource = ResolveSourceName(entry, sourceConfig);
            if (!string.IsNullOrEmpty(resolvedSource))
            {
                game.Source = resolvedSource;
            }
            var resolvedPlatform = ResolvePlatformName(entry, sourceConfig);
            if (!string.IsNullOrEmpty(resolvedPlatform))
            {
                game.Platform = resolvedPlatform;
            }
            if (entry.game_dir != null)
            {
                game.RootFolder = entry.game_dir;
            }
            if (entry.is_installed.HasValue)
            {
                game.Installed = entry.is_installed.Value;
            }
            if (entry.game_version != null)
            {
                game.Version = entry.game_version;
            }

            bool resolveRelative = entry.is_installed ?? (game.Installed ?? false);
            var effectiveGameDir = entry.game_dir ?? game.RootFolder;

            if (entry.application_path != null)
            {
                game.ApplicationPath = ResolvePath(entry.application_path, resolveRelative, effectiveGameDir);
            }
            if (entry.application_arguments != null)
            {
                game.CommandLine = entry.application_arguments;
            }
            if (entry.config_app_path != null)
            {
                game.ConfigurationPath = ResolvePath(entry.config_app_path, resolveRelative, effectiveGameDir);
            }
            if (entry.config_app_arguments != null)
            {
                game.ConfigurationCommandLine = entry.config_app_arguments;
            }

            if (entry.is_favorite.HasValue)
            {
                game.Favorite = entry.is_favorite.Value;
            }
            if (entry.is_broken.HasValue)
            {
                game.Broken = entry.is_broken.Value;
            }
            if (entry.is_portable.HasValue)
            {
                game.Portable = entry.is_portable.Value;
            }
            if (entry.is_hidden.HasValue)
            {
                game.Hide = entry.is_hidden.Value;
            }
            if (entry.use_dosbox.HasValue)
            {
                game.UseDosBox = entry.use_dosbox.Value;
            }
            if (entry.dosbox_config_path != null)
            {
                game.DosBoxConfigurationPath = ResolvePath(entry.dosbox_config_path, resolveRelative, effectiveGameDir);
            }
            if (entry.status != null)
            {
                game.Status = entry.status;
            }
            if (entry.progress != null)
            {
                game.Progress = entry.progress;
            }

            if (entry.metadata != null)
            {
                if (entry.metadata.description != null)
                {
                    game.Notes = entry.metadata.description;
                }
                if (entry.metadata.developers != null && entry.metadata.developers.Count > 0)
                {
                    game.Developer = JoinMetadataList(entry.metadata.developers);
                }
                if (entry.metadata.publishers != null && entry.metadata.publishers.Count > 0)
                {
                    game.Publisher = JoinMetadataList(entry.metadata.publishers);
                }
                if (entry.metadata.genres != null && entry.metadata.genres.Count > 0)
                {
                    game.GenresString = JoinMetadataList(entry.metadata.genres);
                }
                if (entry.metadata.play_modes != null && entry.metadata.play_modes.Count > 0)
                {
                    game.PlayMode = JoinMetadataList(entry.metadata.play_modes);
                }
                if (entry.metadata.regions != null && entry.metadata.regions.Count > 0)
                {
                    game.Region = JoinMetadataList(entry.metadata.regions);
                }
                if (entry.metadata.release_type != null)
                {
                    game.ReleaseType = entry.metadata.release_type;
                }
                if (entry.metadata.max_players.HasValue)
                {
                    game.MaxPlayers = entry.metadata.max_players.Value;
                }
                if (TryParseReleaseDate(entry.metadata.release_date, out var releaseDate))
                {
                    game.ReleaseDate = releaseDate;
                }
                var pickedRating = PickAgeRating(entry.metadata.age_ratings);
                if (!string.IsNullOrEmpty(pickedRating))
                {
                    game.Rating = pickedRating;
                }
                if (entry.metadata.series != null && entry.metadata.series.Count > 0)
                {
                    game.Series = JoinMetadataList(entry.metadata.series);
                }
                if (entry.metadata.video_url != null)
                {
                    game.VideoUrl = entry.metadata.video_url;
                }
                if (entry.metadata.links != null
                    && entry.metadata.links.TryGetValue("wikipedia", out var wikiUrl)
                    && !string.IsNullOrWhiteSpace(wikiUrl))
                {
                    game.WikipediaUrl = wikiUrl;
                }
            }

            if (entry.media != null)
            {
                if (entry.media.manual_path != null)
                {
                    game.ManualPath = string.IsNullOrEmpty(entry.media.manual_path)
                        ? string.Empty
                        : ResolvePath(entry.media.manual_path, true, entry.media.media_dir);
                }
                if (entry.media.music_path != null)
                {
                    game.MusicPath = string.IsNullOrEmpty(entry.media.music_path)
                        ? string.Empty
                        : ResolvePath(entry.media.music_path, true, entry.media.media_dir);
                }
            }

            if (!string.IsNullOrEmpty(gameId))
            {
                UpsertCustomField(game, "Game ID", gameId);
            }
            var resolvedSourceId = ResolveSourceId(entry, sourceConfig);
            if (!string.IsNullOrEmpty(resolvedSourceId))
            {
                UpsertCustomField(game, "Source ID", resolvedSourceId);
            }
            var resolvedPlatformId = ResolvePlatformId(entry, sourceConfig);
            if (!string.IsNullOrEmpty(resolvedPlatformId))
            {
                UpsertCustomField(game, "Platform ID", resolvedPlatformId);
            }
            if (!string.IsNullOrWhiteSpace(entry.metadata_source))
            {
                UpsertCustomField(game, "Metadata Source", entry.metadata_source.Trim());
            }
            if (!string.IsNullOrWhiteSpace(entry.metadata_id))
            {
                UpsertCustomField(game, "Metadata ID", entry.metadata_id.Trim());
            }
            if (!string.IsNullOrWhiteSpace(entry.media_source))
            {
                UpsertCustomField(game, "Media Source", entry.media_source.Trim());
            }
            if (!string.IsNullOrWhiteSpace(entry.media_id))
            {
                UpsertCustomField(game, "Media ID", entry.media_id.Trim());
            }

            if (entry.custom_fields != null)
            {
                foreach (var field in entry.custom_fields)
                {
                    if (!string.IsNullOrEmpty(field.name))
                    {
                        UpsertCustomField(game, field.name, field.value ?? string.Empty);
                    }
                }
            }

            if (entry.addl_apps != null)
            {
                foreach (var appConfig in entry.addl_apps)
                {
                    var appName = appConfig.app_name ?? string.Empty;
                    if (string.IsNullOrEmpty(appName)) continue;

                    var existingApps = game.GetAllAdditionalApplications() ?? Array.Empty<IAdditionalApplication>();
                    var matchedApp = existingApps.FirstOrDefault(a => string.Equals(a.Name, appName, StringComparison.OrdinalIgnoreCase));

                    if (matchedApp == null)
                    {
                        matchedApp = game.AddNewAdditionalApplication();
                    }

                    matchedApp.Name = appName;
                    if (appConfig.app_path != null)
                    {
                        matchedApp.ApplicationPath = appConfig.app_path;
                    }
                    if (appConfig.app_arguments != null)
                    {
                        matchedApp.CommandLine = appConfig.app_arguments;
                    }
                    if (appConfig.auto_run_after.HasValue)
                    {
                        matchedApp.AutoRunAfter = appConfig.auto_run_after.Value;
                    }
                    if (appConfig.auto_run_before.HasValue)
                    {
                        matchedApp.AutoRunBefore = appConfig.auto_run_before.Value;
                    }
                    if (appConfig.wait_for_exit.HasValue)
                    {
                        matchedApp.WaitForExit = appConfig.wait_for_exit.Value;
                    }
                    if (appConfig.priority.HasValue)
                    {
                        matchedApp.Priority = appConfig.priority.Value;
                    }
                }
            }
        }

        internal static string ResolvePath(string? path, bool resolveRelative, string? baseDir)
        {
            if (string.IsNullOrEmpty(path)) return string.Empty;
            if (Path.IsPathRooted(path) || path.Contains("://")) return path;
            if (resolveRelative && !string.IsNullOrEmpty(baseDir))
            {
                var rel = path.StartsWith("./") || path.StartsWith(".\\") ? path.Substring(2) : path;
                return Path.Combine(baseDir, rel.Replace('/', Path.DirectorySeparatorChar));
            }
            return path;
        }

        private static IGame? MatchGame(string gameId, ManifestEntry entry, List<IGame> allGames, List<IGame> sourceGames)
        {
            // 1. Match by global_id (LaunchBox internal Game.Id)
            if (!string.IsNullOrEmpty(entry.global_id))
            {
                var byGlobalId = allGames.FirstOrDefault(g =>
                    string.Equals(g.Id, entry.global_id, StringComparison.OrdinalIgnoreCase));
                if (byGlobalId != null) return byGlobalId;
            }

            // 2. Match by Game ID custom field within source games
            if (!string.IsNullOrEmpty(gameId))
            {
                var byGameId = sourceGames.FirstOrDefault(g =>
                {
                    var fields = g.GetAllCustomFields() ?? Array.Empty<ICustomField>();
                    return fields.Any(cf =>
                        string.Equals(cf.Name, "Game ID", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(cf.Value, gameId, StringComparison.OrdinalIgnoreCase));
                });
                if (byGameId != null) return byGameId;
            }

            // 3. Match by game directory folder name
            var folderName = !string.IsNullOrEmpty(entry.game_dir)
                ? Path.GetFileName(entry.game_dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                : string.Empty;
            if (!string.IsNullOrEmpty(folderName))
            {
                var byFolder = sourceGames.FirstOrDefault(g =>
                    !string.IsNullOrEmpty(g.RootFolder) &&
                    string.Equals(
                        Path.GetFileName(g.RootFolder.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)),
                        folderName,
                        StringComparison.OrdinalIgnoreCase));
                if (byFolder != null) return byFolder;
            }

            // 4. Match by title within source games
            if (!string.IsNullOrEmpty(entry.game_name))
            {
                var byTitle = sourceGames.FirstOrDefault(g =>
                    string.Equals(g.Title, entry.game_name, StringComparison.OrdinalIgnoreCase));
                if (byTitle != null) return byTitle;
            }

            return null;
        }

        internal static Dictionary<string, ManifestEntry> LoadManifest(string path)
        {
            var json = File.ReadAllText(path);
            var options = new JsonSerializerOptions { PropertyNameCaseInsensitive = true };
            return JsonSerializer.Deserialize<Dictionary<string, ManifestEntry>>(json, options) ?? new Dictionary<string, ManifestEntry>();
        }

        internal static string GetLaunchBoxMediaDir(string mediaType, string? mediaRootOverride = null)
        {
            if (!string.IsNullOrEmpty(mediaRootOverride))
            {
                return Path.Combine(mediaRootOverride, mediaType);
            }

            var assemblyPath = System.Reflection.Assembly.GetExecutingAssembly().Location;
            var pluginDir = Path.GetDirectoryName(assemblyPath) ?? AppDomain.CurrentDomain.BaseDirectory;
            var current = new DirectoryInfo(pluginDir);
            for (int i = 0; i < 4 && current != null; i++)
            {
                if (Directory.Exists(Path.Combine(current.FullName, "Data")))
                {
                    return Path.Combine(current.FullName, mediaType);
                }
                current = current.Parent;
            }

            var pluginsDir = Path.GetDirectoryName(pluginDir);
            var lbRoot = Path.GetDirectoryName(pluginsDir) ?? AppDomain.CurrentDomain.BaseDirectory;
            return Path.Combine(lbRoot, mediaType);
        }

        private static string? ResolveMediaFile(string? mediaDir, string? metadataDir, string relPath)
        {
            if (string.IsNullOrEmpty(relPath)) return null;
            if (!string.IsNullOrEmpty(mediaDir))
            {
                var candidate = ResolvePath(relPath, true, mediaDir);
                if (File.Exists(candidate)) return candidate;
            }
            if (!string.IsNullOrEmpty(metadataDir))
            {
                var candidate = ResolvePath(relPath, true, metadataDir);
                if (File.Exists(candidate)) return candidate;
            }
            return null;
        }

        internal static void CopyGameMedia(string gameId, ManifestEntry entry, string? mediaRootOverride = null, SourceConfig? sourceConfig = null)
        {
            if (entry.media == null || string.IsNullOrEmpty(gameId)) return;

            var mediaDir = entry.media.media_dir;
            var metadataDir = entry.metadata?.metadata_dir;
            if (string.IsNullOrEmpty(mediaDir) && string.IsNullOrEmpty(metadataDir)) return;

            var platform = ResolvePlatformName(entry, sourceConfig);
            if (string.IsNullOrEmpty(platform))
            {
                platform = "Windows";
            }

            if (entry.media.image_paths != null && entry.media.image_paths.Count > 0)
            {
                var imagesDir = GetLaunchBoxMediaDir("Images", mediaRootOverride);
                var folderMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "background", "Fanart" },
                    { "cover", "Poster" },
                    { "hero", "Banner" },
                    { "logo", "Clear Logo" },
                    { "icon", "Icon" },
                    { "screenshot", "Screenshot" },
                    { "box_back", "Back" },
                    { "box_3d", "Box - 3D" },
                    { "box_full", "Box - Full" },
                    { "box_spine", "Box - Spine" },
                    { "cart_front", "Cart - Front" },
                    { "cart_back", "Cart - Back" },
                    { "cart_3d", "Cart - 3D" },
                    { "disc", "Disc" },
                    { "screenshot_game_title", "Screenshot - Game Title" },
                    { "screenshot_game_over", "Screenshot - Game Over" },
                    { "screenshot_game_select", "Screenshot - Game Select" },
                    { "screenshot_high_scores", "Screenshot - High Scores" },
                    { "advertisement_flyer_front", "Advertisement Flyer - Front" },
                    { "advertisement_flyer_back", "Advertisement Flyer - Back" }
                };

                CopyMediaBucket(
                    entry.media.image_paths,
                    imagesDir,
                    platform,
                    gameId,
                    mediaDir,
                    metadataDir,
                    folderMap,
                    fallbackCapitalize: false,
                    kind: "image");
            }

            if (entry.media.video_paths != null && entry.media.video_paths.Count > 0)
            {
                var videosDir = GetLaunchBoxMediaDir("Videos", mediaRootOverride);
                var videoFolderMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    { "marquee", "Marquee" },
                    { "recordings", "Recordings" },
                    { "theme", "Theme" },
                    { "trailer", "Trailer" }
                };

                CopyMediaBucket(
                    entry.media.video_paths,
                    videosDir,
                    platform,
                    gameId,
                    mediaDir,
                    metadataDir,
                    videoFolderMap,
                    fallbackCapitalize: true,
                    kind: "video");
            }
        }

        private static void CopyMediaBucket(
            Dictionary<string, string> paths,
            string mediaRootDir,
            string platform,
            string gameId,
            string? mediaDir,
            string? metadataDir,
            Dictionary<string, string> folderMap,
            bool fallbackCapitalize,
            string kind)
        {
            foreach (var kvp in paths)
            {
                var (baseRole, suffix) = ParseRole(kvp.Key);
                var relPath = kvp.Value;
                if (string.IsNullOrEmpty(baseRole) || string.IsNullOrEmpty(relPath))
                {
                    continue;
                }

                if (!folderMap.TryGetValue(baseRole, out var lbSubFolder))
                {
                    if (!fallbackCapitalize) continue;
                    lbSubFolder = char.ToUpperInvariant(baseRole[0]) + baseRole.Substring(1);
                }

                var sourcePath = ResolveMediaFile(mediaDir, metadataDir, relPath);
                if (sourcePath == null) continue;

                var destDir = Path.Combine(mediaRootDir, platform, lbSubFolder);
                var stem = gameId + suffix;
                var ext = Path.GetExtension(sourcePath);
                var destPath = Path.Combine(destDir, stem + ext);

                try
                {
                    if (!Directory.Exists(destDir)) Directory.CreateDirectory(destDir);

                    foreach (var existing in Directory.EnumerateFiles(destDir, stem + ".*"))
                    {
                        if (!string.Equals(existing, destPath, StringComparison.OrdinalIgnoreCase) &&
                            string.Equals(Path.GetFileNameWithoutExtension(existing), stem, StringComparison.OrdinalIgnoreCase))
                        {
                            try
                            {
                                File.Delete(existing);
                            }
                            catch (Exception ex)
                            {
                                System.Diagnostics.Debug.WriteLine($"Failed to remove stale {kind} {existing}: {ex.Message}");
                            }
                        }
                    }

                    var srcInfo = new FileInfo(sourcePath);
                    var dstInfo = new FileInfo(destPath);
                    if (dstInfo.Exists && srcInfo.Length == dstInfo.Length && srcInfo.LastWriteTimeUtc <= dstInfo.LastWriteTimeUtc)
                    {
                        continue;
                    }

                    File.Copy(sourcePath, destPath, true);
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"Failed to copy {kind} {sourcePath} to {destPath}: {ex.Message}");
                }
            }
        }

        internal static (string baseRole, string suffix) ParseRole(string? role)
        {
            if (string.IsNullOrEmpty(role))
            {
                return (string.Empty, string.Empty);
            }

            var baseRole = role;
            var suffix = "";
            var dashIndex = role.LastIndexOf('-');
            if (dashIndex > 0 && dashIndex < role.Length - 1)
            {
                var suffixPart = role.Substring(dashIndex + 1);
                if (int.TryParse(suffixPart, out _))
                {
                    baseRole = role.Substring(0, dashIndex);
                    suffix = "-" + suffixPart;
                }
            }
            return (baseRole, suffix);
        }
    }
}
