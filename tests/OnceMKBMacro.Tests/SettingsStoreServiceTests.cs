using System.IO;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class SettingsStoreServiceTests
{
    public void SaveAndLoad_RoundTripsAllSettingsAndFavourites()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Test_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            var store = new SettingsStoreService(filePath);
            var keyE = new KeyBinding(0x45, 0x12, false, "E");
            var keyF9 = new KeyBinding(0x78, 0x43, false, "F9");
            var keyF10 = new KeyBinding(0x79, 0x44, false, "F10");

            var macro = new MacroDefinition
            {
                Id = "macro-1",
                Name = "Loot & Buff",
                DefaultPlaybackMode = MacroPlaybackMode.RepeatCount,
                DefaultRepeatCount = 4,
                Events = new List<MacroEvent>
                {
                    new(keyE, MacroKeyAction.Down, 0),
                    new(keyE, MacroKeyAction.Up, 25),
                    MacroEvent.CreateMouse(MouseButtonKind.Right, MacroKeyAction.Down, 400, 300, 15),
                    MacroEvent.CreateMouse(MouseButtonKind.Right, MacroKeyAction.Up, 400, 300, 15)
                }
            };

            var settings = new AppSettings
            {
                SchemaVersion = 1,
                TargetKey = keyE,
                Minutes = 1,
                Seconds = 5,
                Milliseconds = 250,
                RandomOffsetEnabled = true,
                RandomOffsetMs = 35,
                MouseButton = MouseButtonKind.XButton1,
                MouseClickType = MouseClickType.Double,
                MouseMinutes = 0,
                MouseSeconds = 2,
                MouseMilliseconds = 150,
                MouseRandomOffsetEnabled = true,
                MouseRandomOffsetMs = 20,
                MouseUseFixedPosition = true,
                MouseFixedX = 800,
                MouseFixedY = 600,
                TriggerHotkey = keyF9,
                EmergencyStopHotkey = keyF10,
                OnlyWhenWindowFocused = true,
                LastTargetWindowProcessName = "notepad",
                SoundOnToggle = false,
                MinimizeToTray = false,
                Macros = new List<MacroDefinition> { macro },
                LastSelectedMacroId = macro.Id,
                LastMacroPlaybackMode = MacroPlaybackMode.LoopUntilStopped,
                LastMacroRepeatCount = 5,
                RecordMouseInMacros = false,
                ReplayMouseAtRecordedPosition = true,
                Favourites = new List<FavouriteItem>
                {
                    FavouritePresetHelper.CreateKeyFavourite("Loot Key", keyE),
                    FavouritePresetHelper.CreateSpamPresetFavourite(
                        "Gathering",
                        keyE,
                        0,
                        1,
                        500,
                        true,
                        40,
                        true,
                        "notepad"),
                    FavouritePresetHelper.CreateMousePresetFavourite(
                        "Quick Click",
                        MouseButtonKind.Right,
                        MouseClickType.Double,
                        true,
                        800,
                        600,
                        0,
                        0,
                        120,
                        true,
                        15,
                        true,
                        "notepad"),
                    FavouritePresetHelper.CreateMacroFavourite(
                        "Boss Buffs",
                        macro,
                        MacroPlaybackMode.RepeatCount,
                        4)
                }
            };

            store.Save(settings);
            TestAssert.True(File.Exists(filePath), "Expected settings.json to exist after Save.");

            var loaded = store.Load();
            TestAssert.Equal(keyE, loaded.TargetKey);
            TestAssert.Equal(1, loaded.Minutes);
            TestAssert.Equal(5, loaded.Seconds);
            TestAssert.Equal(250, loaded.Milliseconds);
            TestAssert.True(loaded.RandomOffsetEnabled);
            TestAssert.Equal(35, loaded.RandomOffsetMs);
            TestAssert.Equal(keyF9, loaded.TriggerHotkey);
            TestAssert.Equal(keyF10, loaded.EmergencyStopHotkey);
            TestAssert.True(loaded.OnlyWhenWindowFocused);
            TestAssert.Equal("notepad", loaded.LastTargetWindowProcessName);
            TestAssert.False(loaded.SoundOnToggle);
            TestAssert.False(loaded.MinimizeToTray);

            TestAssert.Equal(MouseButtonKind.XButton1, loaded.MouseButton);
            TestAssert.Equal(MouseClickType.Double, loaded.MouseClickType);
            TestAssert.Equal(2, loaded.MouseSeconds);
            TestAssert.Equal(150, loaded.MouseMilliseconds);
            TestAssert.True(loaded.MouseRandomOffsetEnabled);
            TestAssert.Equal(20, loaded.MouseRandomOffsetMs);
            TestAssert.True(loaded.MouseUseFixedPosition);
            TestAssert.Equal(800, loaded.MouseFixedX);
            TestAssert.Equal(600, loaded.MouseFixedY);
            TestAssert.False(loaded.RecordMouseInMacros);
            TestAssert.True(loaded.ReplayMouseAtRecordedPosition);

            TestAssert.Equal(1, loaded.Macros.Count);
            TestAssert.Equal("Loot & Buff", loaded.Macros[0].Name);
            TestAssert.Equal(4, loaded.Macros[0].Events.Count);
            TestAssert.Equal(MacroInputKind.Mouse, loaded.Macros[0].Events[2].InputKind);
            TestAssert.Equal(macro.Id, loaded.LastSelectedMacroId);
            TestAssert.Equal(MacroPlaybackMode.LoopUntilStopped, loaded.LastMacroPlaybackMode);
            TestAssert.Equal(5, loaded.LastMacroRepeatCount);

            TestAssert.Equal(4, loaded.Favourites.Count);
            TestAssert.Equal(FavouriteKind.KeyOnly, loaded.Favourites[0].Kind);
            TestAssert.Equal("Loot Key", loaded.Favourites[0].Name);
            TestAssert.Equal(FavouriteKind.SpamPreset, loaded.Favourites[1].Kind);
            TestAssert.Equal("Gathering", loaded.Favourites[1].Name);
            TestAssert.Equal(40, loaded.Favourites[1].RandomOffsetMs);
            TestAssert.Equal(FavouriteKind.MousePreset, loaded.Favourites[2].Kind);
            TestAssert.Equal("Quick Click", loaded.Favourites[2].Name);
            TestAssert.Equal(MouseButtonKind.Right, loaded.Favourites[2].MouseButton);
            TestAssert.Equal(FavouriteKind.Macro, loaded.Favourites[3].Kind);
            TestAssert.Equal("Boss Buffs", loaded.Favourites[3].Name);
            TestAssert.Equal(macro.Id, loaded.Favourites[3].MacroId);
            TestAssert.Equal(MacroPlaybackMode.RepeatCount, loaded.Favourites[3].MacroPlaybackMode);
            TestAssert.Equal(4, loaded.Favourites[3].MacroRepeatCount);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void Load_WhenFileMissing_ReturnsValidDefaults()
    {
        var tempPath = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Missing_{Guid.NewGuid():N}", "settings.json");
        var store = new SettingsStoreService(tempPath);

        var loaded = store.Load();

        TestAssert.NotNull(loaded.TargetKey);
        TestAssert.Equal((ushort)0x46, loaded.TargetKey!.VirtualKey); // F
        TestAssert.NotNull(loaded.TriggerHotkey);
        TestAssert.Equal((ushort)0x75, loaded.TriggerHotkey!.VirtualKey); // F6
        TestAssert.NotNull(loaded.EmergencyStopHotkey);
        TestAssert.Equal((ushort)0x77, loaded.EmergencyStopHotkey!.VirtualKey); // F8
        TestAssert.Equal(100, loaded.Milliseconds);
        TestAssert.True(loaded.SoundOnToggle);
        TestAssert.True(loaded.MinimizeToTray);
        TestAssert.Empty(loaded.Favourites);
    }

    public void Load_WhenJsonCorrupted_RecoversWithDefaults()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Corrupt_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            Directory.CreateDirectory(tempDir);
            File.WriteAllText(filePath, "{ invalid json !!!");

            var store = new SettingsStoreService(filePath);
            var loaded = store.Load();

            TestAssert.NotNull(loaded.TargetKey);
            TestAssert.Equal(100, loaded.Milliseconds);
            TestAssert.True(File.Exists(filePath + ".corrupt.bak"));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void Sanitize_ResolvesHotkeyConflictInHandEditedSettings()
    {
        var keyF = new KeyBinding(0x46, 0x21, false, "F");
        var handEdited = new AppSettings
        {
            TargetKey = keyF,
            TriggerHotkey = keyF, // Conflicting!
            EmergencyStopHotkey = keyF, // Conflicting!
            Minutes = -3,
            Milliseconds = -10
        };

        var sanitized = SettingsStoreService.Sanitize(handEdited);

        TestAssert.False(sanitized.TriggerHotkey!.MatchesPhysicalKey(sanitized.TargetKey));
        TestAssert.False(sanitized.EmergencyStopHotkey!.MatchesPhysicalKey(sanitized.TargetKey));
        TestAssert.False(sanitized.EmergencyStopHotkey!.MatchesPhysicalKey(sanitized.TriggerHotkey));
        TestAssert.Equal(0, sanitized.Minutes);
        TestAssert.Equal(0, sanitized.Milliseconds);
    }

    public void SchemaV1_MigratesToV2_PreservingGeneralSettingsAndPopulatingProfileCollections()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_V1Mig_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            Directory.CreateDirectory(tempDir);
            const string v1Json = """
            {
              "SchemaVersion": 1,
              "TargetKey": { "VirtualKey": 82, "ScanCode": 19, "IsExtended": false, "DisplayName": "R" },
              "Minutes": 0,
              "Seconds": 3,
              "Milliseconds": 120,
              "RandomOffsetEnabled": true,
              "RandomOffsetMs": 25,
              "MouseButton": "Right",
              "MouseClickType": "Double",
              "MouseMilliseconds": 200,
              "TriggerHotkey": { "VirtualKey": 117, "ScanCode": 64, "IsExtended": false, "DisplayName": "F6" },
              "EmergencyStopHotkey": { "VirtualKey": 119, "ScanCode": 66, "IsExtended": false, "DisplayName": "F8" },
              "SoundOnToggle": false,
              "Favourites": [
                {
                  "Id": "fav1",
                  "Name": "Gather R",
                  "Kind": "SpamPreset",
                  "TargetKey": { "VirtualKey": 82, "ScanCode": 19, "IsExtended": false, "DisplayName": "R" },
                  "Milliseconds": 120
                }
              ],
              "Macros": []
            }
            """;

            File.WriteAllText(filePath, v1Json);
            var store = new SettingsStoreService(filePath);
            var loaded = store.Load();

            TestAssert.Equal(2, loaded.SchemaVersion);
            TestAssert.NotNull(loaded.General);
            TestAssert.Equal("R", loaded.General!.Keyboard.TargetKey!.DisplayName);
            TestAssert.Equal(3, loaded.General.Keyboard.Seconds);
            TestAssert.Equal(120, loaded.General.Keyboard.Milliseconds);
            TestAssert.Equal(MouseButtonKind.Right, loaded.General.Mouse.MouseButton);
            TestAssert.Equal(MouseClickType.Double, loaded.General.Mouse.MouseClickType);
            TestAssert.Equal(1, loaded.General.Favourites.Count);
            TestAssert.False(loaded.SoundOnToggle);
            TestAssert.Empty(loaded.Profiles);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void SaveAndLoad_RoundTripsV2PlatformsProfilesAndAssociations()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_V2Round_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            var store = new SettingsStoreService(filePath);
            var keyE = new KeyBinding(0x45, 0x12, false, "E");

            var platform = new PlatformDefinition
            {
                Id = "plat-firefox",
                ProcessName = "firefox",
                ExecutableName = "firefox.exe",
                DisplayName = "Firefox",
                IsMultiGamePlatform = true,
                CachedIconFileName = "native_ff.png"
            };

            var profile = new GameProfile
            {
                Id = "prof-ffxiv",
                Name = "Final Fantasy XIV",
                Icon = new ProfileIconInfo
                {
                    SourceKind = ProfileIconSourceKind.OnlineCached,
                    CachedIconFileName = "online_ffxiv.png",
                    OriginalSourceUrl = "https://example.test/ffxiv.png"
                },
                Configuration = new PresetConfiguration
                {
                    Keyboard = new KeyboardPresetConfig { TargetKey = keyE, Milliseconds = 150 },
                    Mouse = MousePresetConfig.CreateDefault(),
                    Macro = MacroPresetConfig.CreateDefault(),
                    Favourites = new List<FavouriteItem>(),
                    Focus = new FocusPresetConfig { OnlyWhenWindowFocused = true, TargetWindowProcessName = "firefox" }
                }
            };

            var settings = AppSettings.CreateDefault();
            settings.Platforms.Add(platform);
            settings.Profiles.Add(profile);
            settings.PlatformAssociations.Add(new ProfilePlatformAssociation
            {
                Id = "assoc-1",
                ProfileId = profile.Id,
                PlatformId = platform.Id,
                WindowTitleContains = "Final Fantasy XIV",
                UsePlatformOverlay = true
            });
            // Dangling association referencing missing profile must be sanitized away.
            settings.PlatformAssociations.Add(new ProfilePlatformAssociation
            {
                Id = "assoc-orphan",
                ProfileId = "missing-profile",
                PlatformId = platform.Id
            });

            store.Save(settings);
            var loaded = store.Load();

            TestAssert.Equal(1, loaded.Platforms.Count);
            TestAssert.Equal("Firefox", loaded.Platforms[0].DisplayName);
            TestAssert.True(loaded.Platforms[0].IsMultiGamePlatform);
            TestAssert.Equal(1, loaded.Profiles.Count);
            TestAssert.Equal("Final Fantasy XIV", loaded.Profiles[0].Name);
            TestAssert.Equal("E", loaded.Profiles[0].Configuration.Keyboard.TargetKey!.DisplayName);
            TestAssert.Equal(1, loaded.PlatformAssociations.Count);
            TestAssert.Equal("Final Fantasy XIV", loaded.PlatformAssociations[0].WindowTitleContains);
            TestAssert.True(loaded.PlatformAssociations[0].UsePlatformOverlay);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void SaveAndLoad_RoundTripsHoldModeAcrossGeneralProfilesAndFavourites()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Hold_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            var store = new SettingsStoreService(filePath);
            var keyW = new KeyBinding(0x57, 0x11, false, "W");
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Keyboard.TargetKey = keyW;
            general.Keyboard.HoldKey = true;
            general.Mouse.MouseClickType = MouseClickType.Hold;
            general.Favourites.Add(FavouritePresetHelper.CreateSpamPresetFavourite(
                "Auto Walk", keyW, 0, 0, 100, false, 0, false, null, holdKey: true));
            general.Favourites.Add(FavouritePresetHelper.CreateMousePresetFavourite(
                "Hold Aim", MouseButtonKind.Right, MouseClickType.Hold, false, 0, 0, 0, 0, 100, false, 0, false, null));
            settings.ApplyGeneralConfiguration(general);

            settings.Profiles.Add(new GameProfile
            {
                Id = "prof-hold",
                Name = "Hold Profile",
                Configuration = general.Clone()
            });

            store.Save(settings);
            var loaded = store.Load();

            TestAssert.True(loaded.KeyboardHoldMode);
            TestAssert.True(loaded.General!.Keyboard.HoldKey);
            TestAssert.Equal(MouseClickType.Hold, loaded.General.Mouse.MouseClickType);
            TestAssert.Equal(MouseClickType.Hold, loaded.MouseClickType);
            TestAssert.True(loaded.General.Favourites[0].HoldKey);
            TestAssert.Equal(MouseClickType.Hold, loaded.General.Favourites[1].MouseClickType);
            TestAssert.True(loaded.Profiles[0].Configuration.Keyboard.HoldKey);
            TestAssert.Equal(MouseClickType.Hold, loaded.Profiles[0].Configuration.Mouse.MouseClickType);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void SaveAndLoad_RoundTripsAdvancedMouseActionsSpeedAndRecordingHotkeys()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_AdvMacro_{Guid.NewGuid():N}");
        var filePath = Path.Combine(tempDir, "settings.json");

        try
        {
            var store = new SettingsStoreService(filePath);
            var settings = AppSettings.CreateDefault();
            settings.RecordToggleHotkey = new KeyBinding(0x7A, 0x57, false, "F11");
            settings.RecordPauseHotkey = new KeyBinding(0x13, 0x45, false, "Pause");

            var general = PresetConfiguration.CreateDefault();
            general.Macro.MouseRecordMode = MouseRecordMode.ExactPath;
            general.Macro.MacroCoordinateMode = MacroCoordinateMode.WindowRelative;
            general.Macro.LastMacroPlaybackSpeed = 1.5;
            general.Macro.RecordingCountdownEnabled = true;
            general.Macro.Macros.Add(new MacroDefinition
            {
                Id = "adv-1",
                Name = "Drag & Scroll",
                DefaultPlaybackSpeed = 2.0,
                CoordinateMode = MacroCoordinateMode.WindowRelative,
                ReferenceWindowProcessName = "notepad",
                Events = new List<MacroEvent>
                {
                    MacroEvent.CreateMouseMove(10, 20, 0, isWindowRelative: true),
                    MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 10, 20, 10, isWindowRelative: true),
                    MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 120, 220, 40, isWindowRelative: true),
                    MacroEvent.CreateMouseScroll(-120, false, 120, 220, 50, isWindowRelative: true)
                }
            });
            settings.ApplyGeneralConfiguration(general);

            store.Save(settings);
            var loaded = store.Load();

            TestAssert.Equal("F11", loaded.RecordToggleHotkey!.DisplayName);
            TestAssert.Equal("Pause", loaded.RecordPauseHotkey!.DisplayName);
            TestAssert.Equal(MouseRecordMode.ExactPath, loaded.General!.Macro.MouseRecordMode);
            TestAssert.Equal(MacroCoordinateMode.WindowRelative, loaded.General.Macro.MacroCoordinateMode);
            TestAssert.Equal(1.5, loaded.General.Macro.LastMacroPlaybackSpeed);
            TestAssert.True(loaded.General.Macro.RecordingCountdownEnabled);
            TestAssert.Equal(4, loaded.General.Macro.Macros[0].Events.Count);
            TestAssert.Equal(2.0, loaded.General.Macro.Macros[0].DefaultPlaybackSpeed);
            TestAssert.Equal("notepad", loaded.General.Macro.Macros[0].ReferenceWindowProcessName);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
