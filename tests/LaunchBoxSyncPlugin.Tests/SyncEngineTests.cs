using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace LaunchBoxSyncPlugin.Tests
{
    public sealed class SyncEngineTests : IDisposable
    {
        private readonly string _tempDir;

        public SyncEngineTests()
        {
            _tempDir = Path.Combine(Path.GetTempPath(), "LaunchBoxSyncPluginTests_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_tempDir);
        }

        public void Dispose()
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }

        [Fact]
        public void LoadManifest_ParsesV3FieldsIncludingArraysLinksAndInstallSize()
        {
            var manifestPath = Path.Combine(_tempDir, "v3_manifest.json");
            File.WriteAllText(
                manifestPath,
                """
                {
                  "g1": {
                    "game_id": "g1",
                    "game_name": "Example Game",
                    "is_installed": true,
                    "is_favorite": true,
                    "is_broken": true,
                    "is_portable": false,
                    "is_hidden": true,
                    "use_dosbox": true,
                    "dosbox_config_path": "dosbox.conf",
                    "install_size_bytes": 4294967296,
                    "status": "Playing",
                    "progress": "50%",
                    "metadata": {
                      "developers": ["Acme, Inc."],
                      "publishers": ["Pub One, LLC", "Pub Two"],
                      "genres": ["Action", "Adventure"],
                      "series": ["Trails", "Legend"],
                      "age_ratings": ["PEGI 12", "ESRB T"],
                      "links": {
                        "wikipedia": "https://en.wikipedia.org/wiki/Example"
                      },
                      "critic_score": 88,
                      "community_score": 91,
                      "release_date": "2026-07-06T00:00:00",
                      "field_sources": {
                        "title": "igdb",
                        "developers": "igdb"
                      }
                    }
                  }
                }
                """);

            var manifest = SyncEngine.LoadManifest(manifestPath);
            Assert.True(manifest.TryGetValue("g1", out var entry));
            Assert.NotNull(entry);
            Assert.True(entry!.is_favorite);
            Assert.True(entry.is_broken);
            Assert.False(entry.is_portable);
            Assert.True(entry.is_hidden);
            Assert.True(entry.use_dosbox);
            Assert.Equal(4294967296L, entry.install_size_bytes);
            Assert.Equal("Playing", entry.status);
            Assert.Equal("50%", entry.progress);
            Assert.NotNull(entry.metadata);
            Assert.Equal("Acme, Inc.", SyncEngine.JoinMetadataList(entry.metadata!.developers));
            Assert.Equal("Pub One, LLC; Pub Two", SyncEngine.JoinMetadataList(entry.metadata.publishers));
            Assert.Equal("Action; Adventure", SyncEngine.JoinMetadataList(entry.metadata.genres));
            Assert.Equal("Trails; Legend", SyncEngine.JoinMetadataList(entry.metadata.series));
            Assert.Equal("ESRB T", SyncEngine.PickAgeRating(entry.metadata.age_ratings));
            Assert.Equal("https://en.wikipedia.org/wiki/Example", entry.metadata.links?["wikipedia"]);
            Assert.Equal("igdb", entry.metadata.field_sources?["developers"]);
        }

        [Fact]
        public void TryParseReleaseDate_UsesInvariantCultureRegardlessOfThreadCulture()
        {
            var originalCulture = CultureInfo.CurrentCulture;
            try
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
                Assert.True(SyncEngine.TryParseReleaseDate("07/25/2024", out var usDate));
                Assert.Equal(new DateTime(2024, 7, 25), usDate.Date);

                Assert.True(SyncEngine.TryParseReleaseDate("2026-07-06T00:00:00", out var isoDate));
                Assert.Equal(new DateTime(2026, 7, 6), isoDate.Date);

                Assert.False(SyncEngine.TryParseReleaseDate("not-a-date", out _));
            }
            finally
            {
                CultureInfo.CurrentCulture = originalCulture;
            }
        }

        [Fact]
        public void ResolveSourceName_FollowsExplicitConfigAndDisplayMapPrecedence()
        {
            var cfg = new SourceConfig { SourceName = "Override Source", SourceId = "steam", PlatformId = "windows", PlatformName = "Override Platform" };

            Assert.Equal("Explicit", SyncEngine.ResolveSourceName(new ManifestEntry { source_name = " Explicit ", source_id = "steam" }, cfg));
            Assert.Equal("Override Source", SyncEngine.ResolveSourceName(new ManifestEntry { source_id = "steam" }, cfg));
            Assert.Equal("Steam", SyncEngine.ResolveSourceName(new ManifestEntry(), new SourceConfig { SourceId = "steam" }));
            Assert.Equal("Epic Games", SyncEngine.ResolveSourceName(new ManifestEntry { source_id = "epic" }, null));
            Assert.Equal("CustomStore", SyncEngine.ResolveSourceName(new ManifestEntry { source_id = "CustomStore" }, null));

            Assert.Equal("MS-DOS", SyncEngine.ResolvePlatformName(new ManifestEntry { platform_name = " MS-DOS ", platform_id = "windows" }, cfg));
            Assert.Equal("Override Platform", SyncEngine.ResolvePlatformName(new ManifestEntry { platform_id = "windows" }, cfg));
            Assert.Equal("MS-DOS", SyncEngine.ResolvePlatformName(new ManifestEntry { platform_id = "ms-dos" }, null));
        }

        [Fact]
        public void UpdateGameData_PreservesOptionalFieldsWhenOmittedFromManifest()
        {
            var game = LaunchBoxFakes.CreateGame(id: "lb-1", title: "Existing Title");
            game.Favorite = true;
            game.Hide = false;
            game.Broken = false;
            game.Portable = true;
            game.Status = "Completed";
            game.Notes = "Keep these notes";
            game.Rating = "M";
            game.Series = "Keep Series";
            game.ManualPath = @"C:\Manuals\existing.pdf";
            game.MusicPath = @"C:\Music\theme.mp3";
            game.Installed = true;

            var partialEntry = new ManifestEntry
            {
                game_id = "ext-1",
                source_id = "local",
                game_dir = @"C:\Games\Example",
                metadata = new MetadataEntry
                {
                    developers = new List<string> { "Company, Inc." },
                    publishers = new List<string> { "Pub, Ltd." },
                    genres = new List<string> { "RPG", "Strategy" }
                },
                media = null
            };

            SyncEngine.UpdateGameData(game, "ext-1", partialEntry);

            Assert.Equal("Existing Title", game.Title);
            Assert.True(game.Favorite);
            Assert.False(game.Hide);
            Assert.False(game.Broken);
            Assert.True(game.Portable);
            Assert.Equal("Completed", game.Status);
            Assert.Equal("Keep these notes", game.Notes);
            Assert.Equal("M", game.Rating);
            Assert.Equal("Keep Series", game.Series);
            Assert.Equal(@"C:\Manuals\existing.pdf", game.ManualPath);
            Assert.Equal(@"C:\Music\theme.mp3", game.MusicPath);
            Assert.Equal("Company, Inc.", game.Developer);
            Assert.Equal("Pub, Ltd.", game.Publisher);
            Assert.Equal("RPG; Strategy", game.GenresString);
        }

        [Fact]
        public void CopyGameMedia_HandlesEmptyBaseRoleAndCopiesImagesCleanly()
        {
            var mediaSourceDir = Path.Combine(_tempDir, "source_media");
            var lbRootDir = Path.Combine(_tempDir, "launchbox");
            Directory.CreateDirectory(mediaSourceDir);
            Directory.CreateDirectory(lbRootDir);

            var coverFile = Path.Combine(mediaSourceDir, "cover.jpg");
            var trailerFile = Path.Combine(mediaSourceDir, "trailer.mp4");
            File.WriteAllText(coverFile, "img-bytes");
            File.WriteAllText(trailerFile, "vid-bytes");

            var entry = new ManifestEntry
            {
                platform_id = "windows",
                platform_name = "Windows",
                media = new MediaEntry
                {
                    media_dir = mediaSourceDir,
                    image_paths = new Dictionary<string, string>
                    {
                        { "cover-02", "cover.jpg" },
                        { "-02", "cover.jpg" }
                    },
                    video_paths = new Dictionary<string, string>
                    {
                        { "-01", "trailer.mp4" },
                        { "customclip", "trailer.mp4" }
                    }
                }
            };

            SyncEngine.CopyGameMedia("game-123", entry, mediaRootOverride: lbRootDir);

            var expectedImage = Path.Combine(lbRootDir, "Images", "Windows", "Poster", "game-123-02.jpg");
            var expectedCustomVideo = Path.Combine(lbRootDir, "Videos", "Windows", "Customclip", "game-123.mp4");
            Assert.True(File.Exists(expectedImage));
            Assert.True(File.Exists(expectedCustomVideo));
        }

        [Fact]
        public async Task SyncSource_MarshalsDataManagerAccessToUiDispatcher_FromBackgroundThread()
        {
            var manifestPath = Path.Combine(_tempDir, "sync_manifest.json");
            var gameMediaDir = Path.Combine(_tempDir, "media_src");
            var lbRoot = Path.Combine(_tempDir, "lb_root");
            Directory.CreateDirectory(gameMediaDir);
            Directory.CreateDirectory(lbRoot);
            File.WriteAllText(Path.Combine(gameMediaDir, "logo.png"), "logo-bytes");

            File.WriteAllText(
                manifestPath,
                $$"""
                {
                  "ext-100": {
                    "game_id": "ext-100",
                    "source_id": "local",
                    "source_name": "Local",
                    "game_name": "Synced Game",
                    "game_dir": "C:\\Games\\Synced",
                    "platform_id": "windows",
                    "platform_name": "Windows",
                    "is_installed": true,
                    "is_favorite": true,
                    "application_path": "bin\\game.exe",
                    "media": {
                      "media_dir": "{{gameMediaDir.Replace("\\", "\\\\")}}",
                      "image_paths": { "logo": "logo.png" }
                    }
                  }
                }
                """);

            var harness = new FakeDataManagerHarness();
            var refreshCalledOnThreads = new List<int>();

            // Track dispatcher thread cleanly using one persistent UI worker thread
            using var uiQueue = new System.Collections.Concurrent.BlockingCollection<(Action Work, ManualResetEventSlim Done, Exception? Error)>();
            int? dedicatedUiThreadId = null;
            var uiLoop = new Thread(() =>
            {
                dedicatedUiThreadId = Environment.CurrentManagedThreadId;
                foreach (var item in uiQueue.GetConsumingEnumerable())
                {
                    Exception? error = null;
                    try
                    {
                        item.Work();
                    }
                    catch (Exception ex)
                    {
                        error = ex;
                    }
                    finally
                    {
                        uiResults[item.Done] = error;
                        item.Done.Set();
                    }
                }
            });
            uiLoop.Start();

            void DispatchToUiThread(Action action)
            {
                if (Environment.CurrentManagedThreadId == dedicatedUiThreadId)
                {
                    action();
                    return;
                }
                using var done = new ManualResetEventSlim(false);
                uiQueue.Add((action, done, null));
                done.Wait();
                if (uiResults.TryRemove(done, out var err) && err != null)
                {
                    throw err;
                }
            }

            try
            {
                var source = new SourceConfig { ManifestName = "Local", ManifestPath = manifestPath };
                int backgroundThreadId = -1;

                await Task.Run(() =>
                {
                    backgroundThreadId = Environment.CurrentManagedThreadId;
                    SyncEngine.SyncSource(
                        source,
                        syncGames: true,
                        syncMedia: true,
                        progress: null,
                        token: CancellationToken.None,
                        dataManager: harness.Instance,
                        refreshData: () => refreshCalledOnThreads.Add(Environment.CurrentManagedThreadId),
                        uiDispatcher: DispatchToUiThread,
                        mediaRootOverride: lbRoot);
                });

                Assert.NotNull(dedicatedUiThreadId);
                Assert.NotEqual(backgroundThreadId, dedicatedUiThreadId.Value);
                Assert.Equal(1, harness.AddNewGameCount);
                Assert.Equal(1, harness.SaveCount);
                Assert.Single(refreshCalledOnThreads);
                Assert.Equal(dedicatedUiThreadId.Value, refreshCalledOnThreads[0]);
                Assert.NotEmpty(harness.ObservedAccesses);
                Assert.All(harness.ObservedAccesses, access => Assert.Equal(dedicatedUiThreadId.Value, access.ThreadId));

                var savedGame = Assert.Single(harness.Games);
                Assert.Equal("Synced Game", savedGame.Title);
                Assert.True(savedGame.Favorite);
                Assert.Equal(@"C:\Games\Synced\bin\game.exe", savedGame.ApplicationPath);
                Assert.True(File.Exists(Path.Combine(lbRoot, "Images", "Windows", "Clear Logo", $"{savedGame.Id}.png")));
            }
            finally
            {
                uiQueue.CompleteAdding();
                uiLoop.Join();
            }
        }

        private readonly System.Collections.Concurrent.ConcurrentDictionary<ManualResetEventSlim, Exception?> uiResults =
            new System.Collections.Concurrent.ConcurrentDictionary<ManualResetEventSlim, Exception?>();

        [Fact]
        public void SyncSource_CancelledBeforeCommit_DoesNotMutateOrSaveDataManager()
        {
            var manifestPath = Path.Combine(_tempDir, "cancel_manifest.json");
            File.WriteAllText(
                manifestPath,
                """{"ext-1": {"game_id": "ext-1", "game_name": "Should Not Be Added"}}""");

            var harness = new FakeDataManagerHarness();
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            var source = new SourceConfig { ManifestName = "Local", ManifestPath = manifestPath };
            Assert.Throws<OperationCanceledException>(() =>
                SyncEngine.SyncSource(
                    source,
                    syncGames: true,
                    syncMedia: false,
                    progress: null,
                    token: cts.Token,
                    dataManager: harness.Instance,
                    refreshData: () => { },
                    uiDispatcher: a => a()));

            Assert.Equal(0, harness.AddNewGameCount);
            Assert.Equal(0, harness.SaveCount);
            Assert.Empty(harness.Games);
        }

        [Fact]
        public void SyncSelectedGames_MatchesCustomGameIdAndUpdatesOnUiThread()
        {
            var manifestPath = Path.Combine(_tempDir, "selected_manifest.json");
            File.WriteAllText(
                manifestPath,
                """
                {
                  "ext-99": {
                    "game_id": "ext-99",
                    "platform_id": "windows",
                    "source_id": "local",
                    "game_name": "Updated Selected Game",
                    "metadata": {
                      "developers": ["Studio, Inc."]
                    }
                  }
                }
                """);

            var existingGame = LaunchBoxFakes.CreateGame(id: "lb-99", title: "Old Title");
            existingGame.Source = "Local";
            var idField = existingGame.AddNewCustomField();
            idField.Name = "Game ID";
            idField.Value = "ext-99";

            var harness = new FakeDataManagerHarness(new[] { existingGame });
            var sources = new List<SourceConfig>
            {
                new SourceConfig { ManifestName = "Local", ManifestPath = manifestPath }
            };

            bool refreshed = false;
            SyncEngine.SyncSelectedGames(
                new[] { existingGame },
                sources,
                syncGames: true,
                syncMedia: false,
                progress: null,
                token: CancellationToken.None,
                dataManager: harness.Instance,
                refreshData: () => refreshed = true,
                uiDispatcher: a => a());

            Assert.Equal("Updated Selected Game", existingGame.Title);
            Assert.Equal("Studio, Inc.", existingGame.Developer);
            Assert.Equal(1, harness.SaveCount);
            Assert.True(refreshed);
        }

        [Fact]
        public void ResolvePath_ResolvesRelativePathsAndPreservesRootedOrUri()
        {
            Assert.Equal(string.Empty, SyncEngine.ResolvePath(null, true, @"C:\Games\Demo"));
            Assert.Equal(string.Empty, SyncEngine.ResolvePath(string.Empty, true, @"C:\Games\Demo"));
            Assert.Equal(@"C:\Abs\game.exe", SyncEngine.ResolvePath(@"C:\Abs\game.exe", true, @"C:\Games\Demo"));
            Assert.Equal("steam://rungameid/10", SyncEngine.ResolvePath("steam://rungameid/10", true, @"C:\Games\Demo"));
            Assert.Equal(@"C:\Games\Demo\bin\run.exe", SyncEngine.ResolvePath("./bin/run.exe", true, @"C:\Games\Demo"));
            Assert.Equal(@"C:\Games\Demo\run.exe", SyncEngine.ResolvePath(@".\run.exe", true, @"C:\Games\Demo"));
            Assert.Equal("bin/run.exe", SyncEngine.ResolvePath("bin/run.exe", false, @"C:\Games\Demo"));
        }

        [Fact]
        public void JoinMetadataListAndPickAgeRating_HandlesNullWhitespaceAndPreferredEsrb()
        {
            Assert.Equal(string.Empty, SyncEngine.JoinMetadataList(null));
            Assert.Equal(string.Empty, SyncEngine.JoinMetadataList(new List<string> { "  ", "" }));
            Assert.Equal("Alpha; Beta", SyncEngine.JoinMetadataList(new List<string> { " Alpha ", "", "Beta" }));
            Assert.Equal("ESRB T", SyncEngine.PickAgeRating(new List<string> { "PEGI 12", "ESRB T" }));
            Assert.Equal("PEGI 18", SyncEngine.PickAgeRating(new List<string> { "PEGI 18" }));
            Assert.Null(SyncEngine.PickAgeRating(new List<string>()));
        }

        [Fact]
        public void ParseRole_ExtractsNumericSuffixOrPreservesPlainRole()
        {
            Assert.Equal((string.Empty, string.Empty), SyncEngine.ParseRole(null));
            Assert.Equal((string.Empty, string.Empty), SyncEngine.ParseRole(string.Empty));
            Assert.Equal(("cover", string.Empty), SyncEngine.ParseRole("cover"));
            Assert.Equal(("screenshot", "-03"), SyncEngine.ParseRole("screenshot-03"));
            Assert.Equal(("box-front", string.Empty), SyncEngine.ParseRole("box-front"));
            Assert.Equal(("-02", string.Empty), SyncEngine.ParseRole("-02"));
        }

        [Fact]
        public void UpdateGameData_UpsertsCustomFieldsAndAdditionalApplications()
        {
            var game = LaunchBoxFakes.CreateGame(id: "lb-50", title: "App Test");
            var existingField = game.AddNewCustomField();
            existingField.Name = "Game ID";
            existingField.Value = "old-id";

            var existingApp = game.AddNewAdditionalApplication();
            existingApp.Name = "Manual";
            existingApp.ApplicationPath = "old.pdf";

            var entry = new ManifestEntry
            {
                game_id = "new-id",
                platform_id = "windows",
                source_id = "gog",
                metadata_source = "igdb",
                metadata_id = "999",
                media_source = "sgdb",
                media_id = "555",
                custom_fields = new List<CustomFieldConfig>
                {
                    new CustomFieldConfig { name = "Origin", value = "Archive" },
                    new CustomFieldConfig { name = "", value = "Ignored" }
                },
                addl_apps = new List<AddlAppConfig>
                {
                    new AddlAppConfig
                    {
                        app_name = "Manual",
                        app_path = "manual.pdf",
                        app_arguments = "--view",
                        auto_run_before = true,
                        auto_run_after = false,
                        wait_for_exit = true,
                        priority = 2
                    },
                    new AddlAppConfig
                    {
                        app_name = "Soundtrack",
                        app_path = "ost.mp3",
                        priority = 5
                    },
                    new AddlAppConfig { app_name = "" }
                }
            };

            SyncEngine.UpdateGameData(game, "new-id", entry);

            var fields = game.GetAllCustomFields().ToDictionary(f => f.Name, f => f.Value);
            Assert.Equal("new-id", fields["Game ID"]);
            Assert.Equal("gog", fields["Source ID"]);
            Assert.Equal("windows", fields["Platform ID"]);
            Assert.Equal("igdb", fields["Metadata Source"]);
            Assert.Equal("999", fields["Metadata ID"]);
            Assert.Equal("sgdb", fields["Media Source"]);
            Assert.Equal("555", fields["Media ID"]);
            Assert.Equal("Archive", fields["Origin"]);

            var apps = game.GetAllAdditionalApplications();
            Assert.NotNull(apps);
            Assert.Equal(2, apps!.Length);
            Assert.Equal("manual.pdf", existingApp.ApplicationPath);
            Assert.Equal("--view", existingApp.CommandLine);
            Assert.True(existingApp.AutoRunBefore);
            Assert.False(existingApp.AutoRunAfter);
            Assert.True(existingApp.WaitForExit);
            Assert.Equal(2, existingApp.Priority);
            Assert.Contains(apps, a => a.Name == "Soundtrack" && a.ApplicationPath == "ost.mp3" && a.Priority == 5);
        }

        [Fact]
        public void GetLaunchBoxMediaDir_UsesOverrideWhenProvided()
        {
            var expected = Path.Combine(_tempDir, "Images");
            Assert.Equal(expected, SyncEngine.GetLaunchBoxMediaDir("Images", _tempDir));
        }

        [Fact]
        public void InvokeOnUiThread_ExecutesActionWhenNoApplicationExists()
        {
            bool executed = false;
            SyncEngine.InvokeOnUiThread(() => executed = true);
            Assert.True(executed);
        }

        [Fact]
        public void SyncAll_ThrowsOperationCanceledException_WhenPreCancelled()
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var sources = new List<SourceConfig> { new SourceConfig { ManifestName = "Demo" } };

            Assert.Throws<OperationCanceledException>(() => SyncEngine.SyncAll(sources, null, cts.Token));
        }

        [Fact]
        public void SyncAllWithResult_AggregatesCountsAcrossMultipleSources()
        {
            var m1 = Path.Combine(_tempDir, "bulk_1.json");
            var m2 = Path.Combine(_tempDir, "bulk_2.json");
            File.WriteAllText(m1, """{"e1": {"game_id": "e1", "source_id": "epic", "game_name": "Epic One"}}""");
            File.WriteAllText(m2, """{"g1": {"game_id": "g1", "source_id": "gog", "game_name": "GOG One"}}""");

            var harness = new FakeDataManagerHarness();
            var sources = new List<SourceConfig>
            {
                new SourceConfig { Key = "windows_epic", ManifestName = "Windows - Epic", ManifestPath = m1 },
                new SourceConfig { Key = "windows_gog", ManifestName = "Windows - GOG", ManifestPath = m2 }
            };

            var res = SyncEngine.SyncAllWithResult(
                sources,
                syncGames: true,
                syncMedia: false,
                progress: null,
                CancellationToken.None,
                harness.Instance,
                () => { },
                a => a(),
                _tempDir);

            Assert.Equal(2, res.Added);
            Assert.Equal(0, res.Updated);
            Assert.Equal(2, harness.Games.Count);
        }

        [Fact]
        public void DistManifest_DeserializesAndMapsAllV2Fields()
        {
            var repoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));
            var distPath = Path.Combine(repoRoot, "manifest.dist.json");
            Assert.True(File.Exists(distPath), $"Expected manifest.dist.json at {distPath}");

            var manifest = SyncEngine.LoadManifest(distPath);
            Assert.True(manifest.TryGetValue("example_game_id", out var entry));
            Assert.NotNull(entry);
            Assert.Equal("windows", entry!.platform_id);
            Assert.Equal("Windows", entry.platform_name);
            Assert.Equal("local", entry.source_id);
            Assert.Equal("Local", entry.source_name);
            Assert.Equal("Example Game", entry.game_folder);
            Assert.Equal("1.0.0", entry.game_version);
            Assert.NotNull(entry.addl_apps);
            var backupApp = Assert.Single(entry.addl_apps!);
            Assert.Equal("Backup Saves", backupApp.app_name);
            Assert.Equal("--source-id local backuphandler --game-id example_game_id --backup", backupApp.app_arguments);
            Assert.NotNull(entry.media?.asset_sources);

            var game = LaunchBoxFakes.CreateGame(id: entry.global_id!, title: entry.game_name!);
            SyncEngine.UpdateGameData(game, "example_game_id", entry);
            Assert.Equal(@"C:\Games\Example Game\bin\game.exe", game.ApplicationPath);
            Assert.Equal("1.0.0", game.Version);
            Assert.Contains(game.GetAllAdditionalApplications()!, a => a.Name == "Backup Saves");
        }

        [Fact]
        public void SyncSourceWithResult_TargetGameId_SyncsOnlyRequestedGameAndReportsMissing()
        {
            var manifestPath = Path.Combine(_tempDir, "filtered_manifest.json");
            File.WriteAllText(
                manifestPath,
                """
                {
                  "g1": { "game_id": "g1", "source_id": "local", "game_name": "First Game" },
                  "g2": { "game_id": "g2", "source_id": "local", "game_name": "Second Game" }
                }
                """);

            var harness = new FakeDataManagerHarness();
            var source = new SourceConfig { Key = "windows_local", ManifestName = "Local", ManifestPath = manifestPath };

            var res = SyncEngine.SyncSourceWithResult(
                source,
                syncGames: true,
                syncMedia: false,
                progress: null,
                CancellationToken.None,
                harness.Instance,
                () => { },
                a => a(),
                targetGameId: "g2");

            Assert.Equal(1, res.Processed);
            Assert.Equal(1, res.Added);
            Assert.Empty(res.Errors);
            var added = Assert.Single(harness.Games);
            Assert.Equal("Second Game", added.Title);

            var missingRes = SyncEngine.SyncSourceWithResult(
                source,
                syncGames: true,
                syncMedia: false,
                progress: null,
                CancellationToken.None,
                harness.Instance,
                () => { },
                a => a(),
                targetGameId: "does_not_exist");

            Assert.Equal(0, missingRes.Processed);
            Assert.NotEmpty(missingRes.Errors);
        }

        [Fact]
        public void CopyGameMedia_CleansStaleExtensionAndSkipsUnchangedFiles()
        {
            var mediaDir = Path.Combine(_tempDir, "media_cleanup");
            var lbRoot = Path.Combine(_tempDir, "lb_cleanup");
            var posterDir = Path.Combine(lbRoot, "Images", "Windows", "Poster");
            Directory.CreateDirectory(mediaDir);
            Directory.CreateDirectory(posterDir);

            var stalePng = Path.Combine(posterDir, "g-1.png");
            var altImg = Path.Combine(posterDir, "g-1-02.png");
            File.WriteAllText(stalePng, "old-png");
            File.WriteAllText(altImg, "keep-alt");

            var newJpg = Path.Combine(mediaDir, "cover.jpg");
            File.WriteAllText(newJpg, "new-jpg");

            var entry = new ManifestEntry
            {
                platform_id = "windows",
                platform_name = "Windows",
                media = new MediaEntry
                {
                    media_dir = mediaDir,
                    image_paths = new Dictionary<string, string> { { "cover", "cover.jpg" } }
                }
            };

            SyncEngine.CopyGameMedia("g-1", entry, lbRoot);

            var destJpg = Path.Combine(posterDir, "g-1.jpg");
            Assert.False(File.Exists(stalePng));
            Assert.True(File.Exists(altImg));
            Assert.True(File.Exists(destJpg));

            var markerTime = new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(destJpg, markerTime);
            SyncEngine.CopyGameMedia("g-1", entry, lbRoot);
            Assert.Equal(markerTime, File.GetLastWriteTimeUtc(destJpg));
        }
    }
}
