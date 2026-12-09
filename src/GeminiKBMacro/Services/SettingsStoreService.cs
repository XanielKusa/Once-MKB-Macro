using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using GeminiKBMacro.Models;

namespace GeminiKBMacro.Services;

/// <summary>
/// Persists <see cref="AppSettings"/> as indented JSON under %AppData%\Gemini MKB Macro\settings.json
/// with automatic migration from legacy GeminiKBMacro settings, atomic writes, and defensive recovery.
/// </summary>
public sealed class SettingsStoreService : ISettingsStoreService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly object _fileLock = new();
    private readonly bool _allowLegacyMigration;

    public string SettingsFilePath { get; }

    public SettingsStoreService(string? customFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(customFilePath))
        {
            SettingsFilePath = customFilePath;
            _allowLegacyMigration = false;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            SettingsFilePath = Path.Combine(appData, "Gemini MKB Macro", "settings.json");
            _allowLegacyMigration = true;
        }
    }

    public AppSettings Load()
    {
        lock (_fileLock)
        {
            if (_allowLegacyMigration && !File.Exists(SettingsFilePath))
            {
                TryMigrateLegacySettings();
            }

            if (!File.Exists(SettingsFilePath))
            {
                return AppSettings.CreateDefault();
            }

            try
            {
                var json = File.ReadAllText(SettingsFilePath);
                var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions);
                return loaded is null
                    ? AppSettings.CreateDefault()
                    : Sanitize(loaded);
            }
            catch
            {
                TryBackupCorruptFile();
                return AppSettings.CreateDefault();
            }
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        lock (_fileLock)
        {
            var directory = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var json = JsonSerializer.Serialize(settings, JsonOptions);
            var tempPath = SettingsFilePath + ".tmp";
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, SettingsFilePath, overwrite: true);
        }
    }

    /// <summary>
    /// Validates and repairs loaded settings so missing keys, negative numbers,
    /// or hand-edited hotkey conflicts never leave the app in an invalid state.
    /// </summary>
    public static AppSettings Sanitize(AppSettings loaded)
    {
        ArgumentNullException.ThrowIfNull(loaded);

        var defaults = AppSettings.CreateDefault();
        var target = IsValidKey(loaded.TargetKey) ? loaded.TargetKey! : defaults.TargetKey!;
        var trigger = IsValidKey(loaded.TriggerHotkey) ? loaded.TriggerHotkey! : defaults.TriggerHotkey!;
        var emergency = IsValidKey(loaded.EmergencyStopHotkey) ? loaded.EmergencyStopHotkey! : defaults.EmergencyStopHotkey!;

        if (trigger.MatchesPhysicalKey(target))
        {
            trigger = PickNonConflictingHotkey(
                new[]
                {
                    defaults.TriggerHotkey!,
                    KeyBindingFactory.FromVirtualKey(0x76), // F7
                    KeyBindingFactory.FromVirtualKey(0x78), // F9
                    KeyBindingFactory.FromVirtualKey(0x79)  // F10
                },
                target,
                emergency);
        }

        if (emergency.MatchesPhysicalKey(target) || emergency.MatchesPhysicalKey(trigger))
        {
            emergency = PickNonConflictingHotkey(
                new[]
                {
                    defaults.EmergencyStopHotkey!,
                    KeyBindingFactory.FromVirtualKey(0x78), // F9
                    KeyBindingFactory.FromVirtualKey(0x79), // F10
                    KeyBindingFactory.FromVirtualKey(0x7A)  // F11
                },
                target,
                trigger);
        }

        var macros = (loaded.Macros ?? new List<MacroDefinition>())
            .Where(m => m is not null &&
                        !string.IsNullOrWhiteSpace(m.Id) &&
                        !string.IsNullOrWhiteSpace(m.Name))
            .Select(m =>
            {
                var validEvents = (m.Events ?? new List<MacroEvent>())
                    .Where(IsValidMacroEvent)
                    .Select(ev => ev with { DelayFromPreviousMs = Math.Max(0, ev.DelayFromPreviousMs) })
                    .ToList();

                return new MacroDefinition
                {
                    Id = m.Id,
                    Name = m.Name.Trim(),
                    Events = validEvents,
                    DefaultPlaybackMode = Enum.IsDefined(m.DefaultPlaybackMode)
                        ? m.DefaultPlaybackMode
                        : MacroPlaybackMode.Once,
                    DefaultRepeatCount = Math.Max(1, m.DefaultRepeatCount),
                    CreatedUtc = m.CreatedUtc == default ? DateTime.UtcNow : m.CreatedUtc
                };
            })
            .Where(m => m.Events.Count > 0)
            .ToList();

        var validMacroIds = macros.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);

        var favourites = (loaded.Favourites ?? new List<FavouriteItem>())
            .Where(f => f is not null &&
                        !string.IsNullOrWhiteSpace(f.Id) &&
                        !string.IsNullOrWhiteSpace(f.Name) &&
                        IsValidFavourite(f, validMacroIds))
            .Select(f => new FavouriteItem
            {
                Id = f.Id,
                Name = f.Name.Trim(),
                Kind = f.Kind,
                TargetKey = f.TargetKey,
                Minutes = Math.Max(0, f.Minutes),
                Seconds = Math.Max(0, f.Seconds),
                Milliseconds = Math.Max(0, f.Milliseconds),
                RandomOffsetEnabled = f.RandomOffsetEnabled,
                RandomOffsetMs = Math.Max(0, f.RandomOffsetMs),
                OnlyWhenWindowFocused = f.OnlyWhenWindowFocused,
                TargetWindowProcessName = string.IsNullOrWhiteSpace(f.TargetWindowProcessName)
                    ? null
                    : f.TargetWindowProcessName.Trim(),
                MouseButton = f.MouseButton,
                MouseClickType = f.MouseClickType,
                UseFixedMousePosition = f.UseFixedMousePosition,
                FixedMouseX = f.FixedMouseX,
                FixedMouseY = f.FixedMouseY,
                MacroId = f.MacroId,
                MacroPlaybackMode = f.MacroPlaybackMode,
                MacroRepeatCount = f.MacroRepeatCount.HasValue ? Math.Max(1, f.MacroRepeatCount.Value) : null,
                MacroSummary = f.MacroSummary
            })
            .ToList();

        var selectedMacroId = !string.IsNullOrWhiteSpace(loaded.LastSelectedMacroId) &&
                              validMacroIds.Contains(loaded.LastSelectedMacroId)
            ? loaded.LastSelectedMacroId
            : macros.FirstOrDefault()?.Id;

        return new AppSettings
        {
            SchemaVersion = loaded.SchemaVersion <= 0 ? 1 : loaded.SchemaVersion,
            TargetKey = target,
            Minutes = Math.Max(0, loaded.Minutes),
            Seconds = Math.Max(0, loaded.Seconds),
            Milliseconds = Math.Max(0, loaded.Milliseconds),
            RandomOffsetEnabled = loaded.RandomOffsetEnabled,
            RandomOffsetMs = Math.Max(0, loaded.RandomOffsetMs),
            MouseButton = Enum.IsDefined(loaded.MouseButton) ? loaded.MouseButton : MouseButtonKind.Left,
            MouseClickType = Enum.IsDefined(loaded.MouseClickType) ? loaded.MouseClickType : MouseClickType.Single,
            MouseMinutes = Math.Max(0, loaded.MouseMinutes),
            MouseSeconds = Math.Max(0, loaded.MouseSeconds),
            MouseMilliseconds = Math.Max(0, loaded.MouseMilliseconds),
            MouseRandomOffsetEnabled = loaded.MouseRandomOffsetEnabled,
            MouseRandomOffsetMs = Math.Max(0, loaded.MouseRandomOffsetMs),
            MouseUseFixedPosition = loaded.MouseUseFixedPosition,
            MouseFixedX = loaded.MouseFixedX,
            MouseFixedY = loaded.MouseFixedY,
            TriggerHotkey = trigger,
            EmergencyStopHotkey = emergency,
            OnlyWhenWindowFocused = loaded.OnlyWhenWindowFocused,
            LastTargetWindowProcessName = string.IsNullOrWhiteSpace(loaded.LastTargetWindowProcessName)
                ? null
                : loaded.LastTargetWindowProcessName.Trim(),
            SoundOnToggle = loaded.SoundOnToggle,
            MinimizeToTray = loaded.MinimizeToTray,
            Favourites = favourites,
            Macros = macros,
            LastSelectedMacroId = selectedMacroId,
            LastMacroPlaybackMode = Enum.IsDefined(loaded.LastMacroPlaybackMode)
                ? loaded.LastMacroPlaybackMode
                : MacroPlaybackMode.Once,
            LastMacroRepeatCount = Math.Max(1, loaded.LastMacroRepeatCount),
            RecordMouseInMacros = loaded.RecordMouseInMacros,
            ReplayMouseAtRecordedPosition = loaded.ReplayMouseAtRecordedPosition
        };
    }

    private static bool IsValidMacroEvent(MacroEvent? ev)
    {
        if (ev is null)
        {
            return false;
        }

        return ev.InputKind == MacroInputKind.Mouse
            ? ev.MouseButton.HasValue && Enum.IsDefined(ev.MouseButton.Value)
            : IsValidKey(ev.Key);
    }

    private static bool IsValidFavourite(FavouriteItem f, HashSet<string> validMacroIds)
    {
        return f.Kind switch
        {
            FavouriteKind.Macro => !string.IsNullOrWhiteSpace(f.MacroId) && validMacroIds.Contains(f.MacroId),
            FavouriteKind.MousePreset => f.MouseButton.HasValue && Enum.IsDefined(f.MouseButton.Value),
            _ => IsValidKey(f.TargetKey)
        };
    }

    private static bool IsValidKey(KeyBinding? key) =>
        key is not null &&
        (key.VirtualKey != 0 || key.ScanCode != 0) &&
        !string.IsNullOrWhiteSpace(key.DisplayName);

    private static KeyBinding PickNonConflictingHotkey(
        IEnumerable<KeyBinding> candidates,
        KeyBinding existingA,
        KeyBinding existingB)
    {
        foreach (var candidate in candidates)
        {
            if (!candidate.MatchesPhysicalKey(existingA) && !candidate.MatchesPhysicalKey(existingB))
            {
                return candidate;
            }
        }

        return candidates.First();
    }

    private void TryMigrateLegacySettings()
    {
        try
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var legacyPath = Path.Combine(appData, "GeminiKBMacro", "settings.json");
            if (!File.Exists(legacyPath))
            {
                return;
            }

            var directory = Path.GetDirectoryName(SettingsFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.Copy(legacyPath, SettingsFilePath, overwrite: false);
        }
        catch
        {
            // Ignore migration errors and fall back to defaults.
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            var backupPath = SettingsFilePath + ".corrupt.bak";
            File.Copy(SettingsFilePath, backupPath, overwrite: true);
        }
        catch
        {
            // Ignore backup errors if the file is locked or inaccessible.
        }
    }
}
