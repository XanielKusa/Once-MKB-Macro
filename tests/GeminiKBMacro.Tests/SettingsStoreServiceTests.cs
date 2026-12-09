using System.IO;
using GeminiKBMacro.Models;
using GeminiKBMacro.Services;

namespace GeminiKBMacro.Tests;

public class SettingsStoreServiceTests
{
    public void SaveAndLoad_RoundTripsAllSettingsAndFavourites()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"GeminiKBMacro_Test_{Guid.NewGuid():N}");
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
        var tempPath = Path.Combine(Path.GetTempPath(), $"GeminiKBMacro_Missing_{Guid.NewGuid():N}", "settings.json");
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
        var tempDir = Path.Combine(Path.GetTempPath(), $"GeminiKBMacro_Corrupt_{Guid.NewGuid():N}");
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
}
