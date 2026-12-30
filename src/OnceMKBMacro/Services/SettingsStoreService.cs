using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Persists <see cref="AppSettings"/> as indented JSON under %AppData%\Once MKB Macro\settings.json
/// with atomic writes and defensive recovery.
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

    public string SettingsFilePath { get; }

    public SettingsStoreService(string? customFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(customFilePath))
        {
            SettingsFilePath = customFilePath;
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            SettingsFilePath = Path.Combine(appData, "Once MKB Macro", "settings.json");
        }
    }

    public AppSettings Load()
    {
        lock (_fileLock)
        {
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
        var rawGeneral = loaded.SchemaVersion >= 2 && loaded.General is not null
            ? loaded.General
            : new PresetConfiguration
            {
                Keyboard = new KeyboardPresetConfig
                {
                    TargetKey = loaded.TargetKey,
                    Minutes = loaded.Minutes,
                    Seconds = loaded.Seconds,
                    Milliseconds = loaded.Milliseconds,
                    RandomOffsetEnabled = loaded.RandomOffsetEnabled,
                    RandomOffsetMs = loaded.RandomOffsetMs,
                    HoldKey = loaded.KeyboardHoldMode
                },
                Mouse = new MousePresetConfig
                {
                    MouseButton = loaded.MouseButton,
                    MouseClickType = loaded.MouseClickType,
                    Minutes = loaded.MouseMinutes,
                    Seconds = loaded.MouseSeconds,
                    Milliseconds = loaded.MouseMilliseconds,
                    RandomOffsetEnabled = loaded.MouseRandomOffsetEnabled,
                    RandomOffsetMs = loaded.MouseRandomOffsetMs,
                    UseFixedPosition = loaded.MouseUseFixedPosition,
                    FixedX = loaded.MouseFixedX,
                    FixedY = loaded.MouseFixedY
                },
                Macro = new MacroPresetConfig
                {
                    Macros = loaded.Macros ?? new List<MacroDefinition>(),
                    LastSelectedMacroId = loaded.LastSelectedMacroId,
                    LastMacroPlaybackMode = loaded.LastMacroPlaybackMode,
                    LastMacroRepeatCount = loaded.LastMacroRepeatCount,
                    LastMacroPlaybackSpeed = loaded.LastMacroPlaybackSpeed,
                    RecordMouseInMacros = loaded.RecordMouseInMacros,
                    ReplayMouseAtRecordedPosition = loaded.ReplayMouseAtRecordedPosition,
                    MouseRecordMode = loaded.MouseRecordMode,
                    MacroCoordinateMode = loaded.MacroCoordinateMode,
                    RecordingCountdownEnabled = loaded.RecordingCountdownEnabled
                },
                Favourites = loaded.Favourites ?? new List<FavouriteItem>(),
                Focus = new FocusPresetConfig
                {
                    OnlyWhenWindowFocused = loaded.OnlyWhenWindowFocused,
                    TargetWindowProcessName = loaded.LastTargetWindowProcessName
                }
            };

        var target = IsValidKey(rawGeneral.Keyboard?.TargetKey)
            ? rawGeneral.Keyboard!.TargetKey!
            : defaults.TargetKey!;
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

        var recordToggleCleared = loaded.RecordToggleHotkeyExplicitlyCleared;
        KeyBinding? recordToggle = null;
        if (!recordToggleCleared)
        {
            recordToggle = IsValidKey(loaded.RecordToggleHotkey)
                ? loaded.RecordToggleHotkey!
                : defaults.RecordToggleHotkey!;

            if (recordToggle.MatchesPhysicalKey(target) ||
                recordToggle.MatchesPhysicalKey(trigger) ||
                recordToggle.MatchesPhysicalKey(emergency))
            {
                recordToggle = PickNonConflictingHotkey(
                    new[]
                    {
                        defaults.RecordToggleHotkey!,
                        KeyBindingFactory.FromVirtualKey(0x7A), // F11
                        KeyBindingFactory.FromVirtualKey(0x7B), // F12
                        KeyBindingFactory.FromVirtualKey(0x78), // F9
                        KeyBindingFactory.FromVirtualKey(0x13)  // Pause
                    },
                    target,
                    trigger,
                    emergency);
            }
        }

        var recordPauseCleared = loaded.RecordPauseHotkeyExplicitlyCleared;
        KeyBinding? recordPause = null;
        if (!recordPauseCleared)
        {
            recordPause = IsValidKey(loaded.RecordPauseHotkey)
                ? loaded.RecordPauseHotkey!
                : defaults.RecordPauseHotkey!;

            if (recordPause.MatchesPhysicalKey(trigger) ||
                recordPause.MatchesPhysicalKey(emergency) ||
                (recordToggle is not null && recordPause.MatchesPhysicalKey(recordToggle)))
            {
                recordPause = PickNonConflictingHotkey(
                    new[]
                    {
                        defaults.RecordPauseHotkey!,
                        KeyBindingFactory.FromVirtualKey(0x13), // Pause
                        KeyBindingFactory.FromVirtualKey(0x7A), // F11
                        KeyBindingFactory.FromVirtualKey(0x7B)  // F12
                    },
                    trigger,
                    emergency,
                    recordToggle);
            }
        }

        var sanitizedGeneral = SanitizePresetConfiguration(rawGeneral, target);
        var sanitizedPlatforms = SanitizePlatforms(loaded.Platforms);
        var validPlatformIds = sanitizedPlatforms.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var sanitizedProfiles = SanitizeProfiles(loaded.Profiles);
        var validProfileIds = sanitizedProfiles.Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        var sanitizedAssociations = SanitizeAssociations(loaded.PlatformAssociations, validProfileIds, validPlatformIds);
        var sanitizedCustomThemes = SanitizeCustomThemes(loaded.CustomThemes);
        var activeThemeId = SanitizeActiveThemeId(loaded.ActiveThemeId, sanitizedCustomThemes);

        var result = new AppSettings
        {
            SchemaVersion = 2,
            TriggerHotkey = trigger,
            EmergencyStopHotkey = emergency,
            RecordToggleHotkey = recordToggle,
            RecordPauseHotkey = recordPause,
            RecordToggleHotkeyExplicitlyCleared = recordToggleCleared,
            RecordPauseHotkeyExplicitlyCleared = recordPauseCleared,
            SoundOnToggle = loaded.SoundOnToggle,
            MinimizeToTray = loaded.MinimizeToTray,
            ActiveThemeId = activeThemeId,
            CustomThemes = sanitizedCustomThemes,
            Platforms = sanitizedPlatforms,
            Profiles = sanitizedProfiles,
            PlatformAssociations = sanitizedAssociations
        };

        result.ApplyGeneralConfiguration(sanitizedGeneral);
        return result;
    }

    public static PresetConfiguration SanitizePresetConfiguration(
        PresetConfiguration? source,
        KeyBinding? fallbackTargetKey = null)
    {
        var defaults = PresetConfiguration.CreateDefault();
        var raw = source ?? defaults;
        var rawKeyboard = raw.Keyboard ?? defaults.Keyboard;
        var rawMouse = raw.Mouse ?? defaults.Mouse;
        var rawMacro = raw.Macro ?? defaults.Macro;
        var rawFocus = raw.Focus ?? defaults.Focus;

        var target = IsValidKey(rawKeyboard.TargetKey)
            ? rawKeyboard.TargetKey!
            : (fallbackTargetKey ?? KeyBindingFactory.DefaultTargetKey);

        var macros = (rawMacro.Macros ?? new List<MacroDefinition>())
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
                    Id = m.Id.Trim(),
                    Name = m.Name.Trim(),
                    Events = validEvents,
                    DefaultPlaybackMode = Enum.IsDefined(m.DefaultPlaybackMode)
                        ? m.DefaultPlaybackMode
                        : MacroPlaybackMode.Once,
                    DefaultRepeatCount = Math.Max(1, m.DefaultRepeatCount),
                    DefaultPlaybackSpeed = MacroDefinition.ClampPlaybackSpeed(m.DefaultPlaybackSpeed),
                    CoordinateMode = Enum.IsDefined(m.CoordinateMode)
                        ? m.CoordinateMode
                        : MacroCoordinateMode.ScreenAbsolute,
                    ReferenceWindowProcessName = string.IsNullOrWhiteSpace(m.ReferenceWindowProcessName)
                        ? null
                        : m.ReferenceWindowProcessName.Trim(),
                    CreatedUtc = m.CreatedUtc == default ? DateTime.UtcNow : m.CreatedUtc
                };
            })
            .Where(m => m.Events.Count > 0)
            .ToList();

        var validMacroIds = macros.Select(m => m.Id).ToHashSet(StringComparer.Ordinal);

        var favourites = (raw.Favourites ?? new List<FavouriteItem>())
            .Where(f => f is not null &&
                        !string.IsNullOrWhiteSpace(f.Id) &&
                        !string.IsNullOrWhiteSpace(f.Name) &&
                        IsValidFavourite(f, validMacroIds))
            .Select(f => new FavouriteItem
            {
                Id = f.Id.Trim(),
                Name = f.Name.Trim(),
                Kind = Enum.IsDefined(f.Kind) ? f.Kind : FavouriteKind.KeyOnly,
                TargetKey = f.TargetKey,
                Minutes = Math.Max(0, f.Minutes),
                Seconds = Math.Max(0, f.Seconds),
                Milliseconds = Math.Max(0, f.Milliseconds),
                RandomOffsetEnabled = f.RandomOffsetEnabled,
                RandomOffsetMs = Math.Max(0, f.RandomOffsetMs),
                HoldKey = f.HoldKey,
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
                MacroPlaybackMode = f.MacroPlaybackMode.HasValue && Enum.IsDefined(f.MacroPlaybackMode.Value)
                    ? f.MacroPlaybackMode
                    : null,
                MacroRepeatCount = f.MacroRepeatCount.HasValue ? Math.Max(1, f.MacroRepeatCount.Value) : null,
                MacroPlaybackSpeed = f.MacroPlaybackSpeed.HasValue
                    ? MacroDefinition.ClampPlaybackSpeed(f.MacroPlaybackSpeed.Value)
                    : null,
                MacroSummary = f.MacroSummary,
                CustomTriggerHotkey = IsValidKey(f.CustomTriggerHotkey) ? f.CustomTriggerHotkey : null
            })
            .ToList();

        var selectedMacroId = !string.IsNullOrWhiteSpace(rawMacro.LastSelectedMacroId) &&
                              validMacroIds.Contains(rawMacro.LastSelectedMacroId)
            ? rawMacro.LastSelectedMacroId
            : macros.FirstOrDefault()?.Id;

        return new PresetConfiguration
        {
            Keyboard = new KeyboardPresetConfig
            {
                TargetKey = target,
                Minutes = Math.Max(0, rawKeyboard.Minutes),
                Seconds = Math.Max(0, rawKeyboard.Seconds),
                Milliseconds = Math.Max(0, rawKeyboard.Milliseconds),
                RandomOffsetEnabled = rawKeyboard.RandomOffsetEnabled,
                RandomOffsetMs = Math.Max(0, rawKeyboard.RandomOffsetMs),
                HoldKey = rawKeyboard.HoldKey
            },
            Mouse = new MousePresetConfig
            {
                MouseButton = Enum.IsDefined(rawMouse.MouseButton) ? rawMouse.MouseButton : MouseButtonKind.Left,
                MouseClickType = Enum.IsDefined(rawMouse.MouseClickType) ? rawMouse.MouseClickType : MouseClickType.Single,
                Minutes = Math.Max(0, rawMouse.Minutes),
                Seconds = Math.Max(0, rawMouse.Seconds),
                Milliseconds = Math.Max(0, rawMouse.Milliseconds),
                RandomOffsetEnabled = rawMouse.RandomOffsetEnabled,
                RandomOffsetMs = Math.Max(0, rawMouse.RandomOffsetMs),
                UseFixedPosition = rawMouse.UseFixedPosition,
                FixedX = rawMouse.FixedX,
                FixedY = rawMouse.FixedY
            },
            Macro = new MacroPresetConfig
            {
                Macros = macros,
                LastSelectedMacroId = selectedMacroId,
                LastMacroPlaybackMode = Enum.IsDefined(rawMacro.LastMacroPlaybackMode)
                    ? rawMacro.LastMacroPlaybackMode
                    : MacroPlaybackMode.Once,
                LastMacroRepeatCount = Math.Max(1, rawMacro.LastMacroRepeatCount),
                LastMacroPlaybackSpeed = MacroDefinition.ClampPlaybackSpeed(rawMacro.LastMacroPlaybackSpeed),
                RecordMouseInMacros = rawMacro.RecordMouseInMacros,
                ReplayMouseAtRecordedPosition = rawMacro.ReplayMouseAtRecordedPosition,
                MouseRecordMode = Enum.IsDefined(rawMacro.MouseRecordMode)
                    ? rawMacro.MouseRecordMode
                    : MouseRecordMode.ActionsOnly,
                MacroCoordinateMode = Enum.IsDefined(rawMacro.MacroCoordinateMode)
                    ? rawMacro.MacroCoordinateMode
                    : MacroCoordinateMode.ScreenAbsolute,
                RecordingCountdownEnabled = rawMacro.RecordingCountdownEnabled
            },
            Favourites = favourites,
            Focus = new FocusPresetConfig
            {
                OnlyWhenWindowFocused = rawFocus.OnlyWhenWindowFocused,
                TargetWindowProcessName = string.IsNullOrWhiteSpace(rawFocus.TargetWindowProcessName)
                    ? null
                    : rawFocus.TargetWindowProcessName.Trim()
            }
        };
    }

    private static List<PlatformDefinition> SanitizePlatforms(IEnumerable<PlatformDefinition>? rawPlatforms)
    {
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<PlatformDefinition>();

        foreach (var p in rawPlatforms ?? Enumerable.Empty<PlatformDefinition>())
        {
            if (p is null || string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.ProcessName))
            {
                continue;
            }

            var id = p.Id.Trim();
            if (!seenIds.Add(id))
            {
                continue;
            }

            var processName = p.ProcessName.Trim();
            var exeName = string.IsNullOrWhiteSpace(p.ExecutableName)
                ? $"{processName}.exe"
                : p.ExecutableName.Trim();

            results.Add(new PlatformDefinition
            {
                Id = id,
                ProcessName = processName,
                ExecutableName = exeName,
                ExecutablePath = string.IsNullOrWhiteSpace(p.ExecutablePath) ? null : p.ExecutablePath.Trim(),
                DisplayName = string.IsNullOrWhiteSpace(p.DisplayName) ? processName : p.DisplayName.Trim(),
                IsMultiGamePlatform = p.IsMultiGamePlatform ||
                                      ApplicationMetadataResolver.IsMultiGamePlatform(processName, exeName, p.DisplayName),
                CachedIconFileName = SanitizeCachedFileName(p.CachedIconFileName)
            });
        }

        return results;
    }

    private static List<GameProfile> SanitizeProfiles(IEnumerable<GameProfile>? rawProfiles)
    {
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<GameProfile>();

        foreach (var p in rawProfiles ?? Enumerable.Empty<GameProfile>())
        {
            if (p is null || string.IsNullOrWhiteSpace(p.Id) || string.IsNullOrWhiteSpace(p.Name))
            {
                continue;
            }

            var id = p.Id.Trim();
            if (!seenIds.Add(id))
            {
                continue;
            }

            var icon = p.Icon ?? new ProfileIconInfo();
            var cachedName = SanitizeCachedFileName(icon.CachedIconFileName);
            var sourceKind = Enum.IsDefined(icon.SourceKind) ? icon.SourceKind : ProfileIconSourceKind.None;
            if (cachedName is null && sourceKind != ProfileIconSourceKind.None)
            {
                sourceKind = ProfileIconSourceKind.None;
            }

            results.Add(new GameProfile
            {
                Id = id,
                Name = p.Name.Trim(),
                Icon = new ProfileIconInfo
                {
                    SourceKind = sourceKind,
                    CachedIconFileName = cachedName,
                    OriginalSourceUrl = string.IsNullOrWhiteSpace(icon.OriginalSourceUrl)
                        ? null
                        : icon.OriginalSourceUrl.Trim()
                },
                Configuration = SanitizePresetConfiguration(p.Configuration),
                Notes = string.IsNullOrWhiteSpace(p.Notes) ? null : p.Notes.Trim(),
                SourceAttribution = string.IsNullOrWhiteSpace(p.SourceAttribution) ? null : p.SourceAttribution.Trim(),
                CreatedUtc = p.CreatedUtc == default ? DateTime.UtcNow : p.CreatedUtc,
                UpdatedUtc = p.UpdatedUtc == default ? DateTime.UtcNow : p.UpdatedUtc,
                IsSessionOnly = false
            });
        }

        return results;
    }

    private static List<ProfilePlatformAssociation> SanitizeAssociations(
        IEnumerable<ProfilePlatformAssociation>? rawAssociations,
        HashSet<string> validProfileIds,
        HashSet<string> validPlatformIds)
    {
        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        var seenComposite = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<ProfilePlatformAssociation>();

        foreach (var a in rawAssociations ?? Enumerable.Empty<ProfilePlatformAssociation>())
        {
            if (a is null ||
                string.IsNullOrWhiteSpace(a.ProfileId) ||
                string.IsNullOrWhiteSpace(a.PlatformId))
            {
                continue;
            }

            var profileId = a.ProfileId.Trim();
            var platformId = a.PlatformId.Trim();
            if (!validProfileIds.Contains(profileId) || !validPlatformIds.Contains(platformId))
            {
                continue;
            }

            var titleRule = string.IsNullOrWhiteSpace(a.WindowTitleContains) ? null : a.WindowTitleContains.Trim();
            var compositeKey = $"{profileId}|{platformId}|{titleRule ?? string.Empty}";
            if (!seenComposite.Add(compositeKey))
            {
                continue;
            }

            var id = string.IsNullOrWhiteSpace(a.Id) ? Guid.NewGuid().ToString("N") : a.Id.Trim();
            if (!seenIds.Add(id))
            {
                id = Guid.NewGuid().ToString("N");
                seenIds.Add(id);
            }

            results.Add(new ProfilePlatformAssociation
            {
                Id = id,
                ProfileId = profileId,
                PlatformId = platformId,
                WindowTitleContains = titleRule,
                UsePlatformOverlay = a.UsePlatformOverlay,
                CreatedUtc = a.CreatedUtc == default ? DateTime.UtcNow : a.CreatedUtc,
                LastUsedUtc = a.LastUsedUtc == default ? DateTime.UtcNow : a.LastUsedUtc
            });
        }

        return results;
    }

    private static List<ThemeDefinition> SanitizeCustomThemes(IEnumerable<ThemeDefinition>? rawThemes)
    {
        var defaultPalette = ThemeService.GetDefaultPalette();
        var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var results = new List<ThemeDefinition>();

        foreach (var theme in rawThemes ?? Enumerable.Empty<ThemeDefinition>())
        {
            if (theme is null || string.IsNullOrWhiteSpace(theme.Name))
            {
                continue;
            }

            var id = theme.Id?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(id) ||
                ThemeService.IsBuiltInThemeId(id) ||
                !seenIds.Add(id))
            {
                id = $"custom-{Guid.NewGuid():N}";
                seenIds.Add(id);
            }

            var name = theme.Name.Trim();
            if (name.Length > 60)
            {
                name = name[..60].Trim();
            }

            results.Add(new ThemeDefinition
            {
                Id = id,
                Name = name,
                IsBuiltIn = false,
                BaseThemeId = string.IsNullOrWhiteSpace(theme.BaseThemeId) ? null : theme.BaseThemeId.Trim(),
                IsAiImported = theme.IsAiImported,
                Palette = (theme.Palette ?? new ThemePalette()).Sanitized(defaultPalette),
                CreatedUtc = theme.CreatedUtc == default ? DateTime.UtcNow : theme.CreatedUtc,
                UpdatedUtc = theme.UpdatedUtc == default ? DateTime.UtcNow : theme.UpdatedUtc
            });
        }

        return results;
    }

    private static string SanitizeActiveThemeId(string? rawThemeId, IReadOnlyCollection<ThemeDefinition> customThemes)
    {
        if (string.IsNullOrWhiteSpace(rawThemeId))
        {
            return ThemeService.DefaultThemeId;
        }

        var trimmed = rawThemeId.Trim();
        if (ThemeService.IsBuiltInThemeId(trimmed))
        {
            return trimmed;
        }

        return customThemes.Any(t => string.Equals(t.Id, trimmed, StringComparison.OrdinalIgnoreCase))
            ? trimmed
            : ThemeService.DefaultThemeId;
    }

    private static string? SanitizeCachedFileName(string? fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return null;
        }

        var trimmed = Path.GetFileName(fileName.Trim());
        return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
    }

    private static bool IsValidMacroEvent(MacroEvent? ev)
    {
        if (ev is null || !Enum.IsDefined(ev.Action))
        {
            return false;
        }

        if (ev.InputKind == MacroInputKind.Mouse)
        {
            return ev.Action switch
            {
                MacroKeyAction.Move => true,
                MacroKeyAction.ScrollVertical or MacroKeyAction.ScrollHorizontal => ev.ScrollDelta != 0,
                _ => ev.MouseButton.HasValue && Enum.IsDefined(ev.MouseButton.Value)
            };
        }

        return ev.Action is MacroKeyAction.Down or MacroKeyAction.Up && IsValidKey(ev.Key);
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
        params KeyBinding?[] existing)
    {
        foreach (var candidate in candidates)
        {
            if (existing.All(k => k is null || !candidate.MatchesPhysicalKey(k)))
            {
                return candidate;
            }
        }

        return candidates.First();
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
