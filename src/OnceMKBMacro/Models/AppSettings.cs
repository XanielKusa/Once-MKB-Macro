using OnceMKBMacro.Services;

namespace OnceMKBMacro.Models;

/// <summary>
/// Persisted application settings, macros, and favourites stored as JSON in %AppData%.
/// </summary>
public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;

    // Keyboard Spammer settings
    public KeyBinding? TargetKey { get; set; }
    public int Minutes { get; set; }
    public int Seconds { get; set; }
    public int Milliseconds { get; set; } = 100;
    public bool RandomOffsetEnabled { get; set; }
    public int RandomOffsetMs { get; set; } = 15;
    public bool KeyboardHoldMode { get; set; }

    // Separate Mouse Auto Clicker settings
    public MouseButtonKind MouseButton { get; set; } = MouseButtonKind.Left;
    public MouseClickType MouseClickType { get; set; } = MouseClickType.Single;
    public int MouseMinutes { get; set; }
    public int MouseSeconds { get; set; }
    public int MouseMilliseconds { get; set; } = 100;
    public bool MouseRandomOffsetEnabled { get; set; }
    public int MouseRandomOffsetMs { get; set; } = 15;
    public bool MouseUseFixedPosition { get; set; }
    public int MouseFixedX { get; set; }
    public int MouseFixedY { get; set; }

    // Global Hotkeys & Shared Options
    public KeyBinding? TriggerHotkey { get; set; }
    public KeyBinding? EmergencyStopHotkey { get; set; }
    public KeyBinding? RecordToggleHotkey { get; set; }
    public KeyBinding? RecordPauseHotkey { get; set; }
    public bool RecordToggleHotkeyExplicitlyCleared { get; set; }
    public bool RecordPauseHotkeyExplicitlyCleared { get; set; }
    public bool OnlyWhenWindowFocused { get; set; }
    public string? LastTargetWindowProcessName { get; set; }
    public bool SoundOnToggle { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;

    // Appearance & Themes
    public string ActiveThemeId { get; set; } = ThemeService.DefaultThemeId;
    public List<ThemeDefinition> CustomThemes { get; set; } = new();

    // Favourites & Macros
    public List<FavouriteItem> Favourites { get; set; } = new();
    public List<MacroDefinition> Macros { get; set; } = new();
    public string? LastSelectedMacroId { get; set; }
    public MacroPlaybackMode LastMacroPlaybackMode { get; set; } = MacroPlaybackMode.Once;
    public int LastMacroRepeatCount { get; set; } = 3;
    public double LastMacroPlaybackSpeed { get; set; } = 1.0;
    public bool RecordMouseInMacros { get; set; } = true;
    public bool ReplayMouseAtRecordedPosition { get; set; }
    public MouseRecordMode MouseRecordMode { get; set; } = MouseRecordMode.ActionsOnly;
    public MacroCoordinateMode MacroCoordinateMode { get; set; } = MacroCoordinateMode.ScreenAbsolute;
    public bool RecordingCountdownEnabled { get; set; }

    // Schema v2: Structured General preset + Focused Apps platforms, reusable game profiles, and associations
    public PresetConfiguration? General { get; set; }
    public List<PlatformDefinition> Platforms { get; set; } = new();
    public List<GameProfile> Profiles { get; set; } = new();
    public List<ProfilePlatformAssociation> PlatformAssociations { get; set; } = new();

    public PresetConfiguration ExtractGeneralConfiguration()
    {
        if (General is not null)
        {
            return General.Clone();
        }

        return new PresetConfiguration
        {
            Keyboard = new KeyboardPresetConfig
            {
                TargetKey = TargetKey,
                Minutes = Minutes,
                Seconds = Seconds,
                Milliseconds = Milliseconds,
                RandomOffsetEnabled = RandomOffsetEnabled,
                RandomOffsetMs = RandomOffsetMs,
                HoldKey = KeyboardHoldMode
            },
            Mouse = new MousePresetConfig
            {
                MouseButton = MouseButton,
                MouseClickType = MouseClickType,
                Minutes = MouseMinutes,
                Seconds = MouseSeconds,
                Milliseconds = MouseMilliseconds,
                RandomOffsetEnabled = MouseRandomOffsetEnabled,
                RandomOffsetMs = MouseRandomOffsetMs,
                UseFixedPosition = MouseUseFixedPosition,
                FixedX = MouseFixedX,
                FixedY = MouseFixedY
            },
            Macro = new MacroPresetConfig
            {
                Macros = Macros?.ToList() ?? new List<MacroDefinition>(),
                LastSelectedMacroId = LastSelectedMacroId,
                LastMacroPlaybackMode = LastMacroPlaybackMode,
                LastMacroRepeatCount = LastMacroRepeatCount,
                LastMacroPlaybackSpeed = LastMacroPlaybackSpeed,
                RecordMouseInMacros = RecordMouseInMacros,
                ReplayMouseAtRecordedPosition = ReplayMouseAtRecordedPosition,
                MouseRecordMode = MouseRecordMode,
                MacroCoordinateMode = MacroCoordinateMode,
                RecordingCountdownEnabled = RecordingCountdownEnabled
            },
            Favourites = Favourites?.ToList() ?? new List<FavouriteItem>(),
            Focus = new FocusPresetConfig
            {
                OnlyWhenWindowFocused = OnlyWhenWindowFocused,
                TargetWindowProcessName = LastTargetWindowProcessName
            }
        };
    }

    public void ApplyGeneralConfiguration(PresetConfiguration config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var cloned = config.Clone();
        General = cloned;

        TargetKey = cloned.Keyboard.TargetKey;
        Minutes = cloned.Keyboard.Minutes;
        Seconds = cloned.Keyboard.Seconds;
        Milliseconds = cloned.Keyboard.Milliseconds;
        RandomOffsetEnabled = cloned.Keyboard.RandomOffsetEnabled;
        RandomOffsetMs = cloned.Keyboard.RandomOffsetMs;
        KeyboardHoldMode = cloned.Keyboard.HoldKey;

        MouseButton = cloned.Mouse.MouseButton;
        MouseClickType = cloned.Mouse.MouseClickType;
        MouseMinutes = cloned.Mouse.Minutes;
        MouseSeconds = cloned.Mouse.Seconds;
        MouseMilliseconds = cloned.Mouse.Milliseconds;
        MouseRandomOffsetEnabled = cloned.Mouse.RandomOffsetEnabled;
        MouseRandomOffsetMs = cloned.Mouse.RandomOffsetMs;
        MouseUseFixedPosition = cloned.Mouse.UseFixedPosition;
        MouseFixedX = cloned.Mouse.FixedX;
        MouseFixedY = cloned.Mouse.FixedY;

        Macros = cloned.Macro.Macros;
        LastSelectedMacroId = cloned.Macro.LastSelectedMacroId;
        LastMacroPlaybackMode = cloned.Macro.LastMacroPlaybackMode;
        LastMacroRepeatCount = cloned.Macro.LastMacroRepeatCount;
        LastMacroPlaybackSpeed = cloned.Macro.LastMacroPlaybackSpeed;
        RecordMouseInMacros = cloned.Macro.RecordMouseInMacros;
        ReplayMouseAtRecordedPosition = cloned.Macro.ReplayMouseAtRecordedPosition;
        MouseRecordMode = cloned.Macro.MouseRecordMode;
        MacroCoordinateMode = cloned.Macro.MacroCoordinateMode;
        RecordingCountdownEnabled = cloned.Macro.RecordingCountdownEnabled;

        Favourites = cloned.Favourites;
        OnlyWhenWindowFocused = cloned.Focus.OnlyWhenWindowFocused;
        LastTargetWindowProcessName = cloned.Focus.TargetWindowProcessName;
    }

    public static AppSettings CreateDefault() => new()
    {
        SchemaVersion = 2,
        TargetKey = KeyBindingFactory.DefaultTargetKey,
        Minutes = 0,
        Seconds = 0,
        Milliseconds = 100,
        RandomOffsetEnabled = false,
        RandomOffsetMs = 15,
        KeyboardHoldMode = false,
        MouseButton = MouseButtonKind.Left,
        MouseClickType = MouseClickType.Single,
        MouseMinutes = 0,
        MouseSeconds = 0,
        MouseMilliseconds = 100,
        MouseRandomOffsetEnabled = false,
        MouseRandomOffsetMs = 15,
        MouseUseFixedPosition = false,
        MouseFixedX = 0,
        MouseFixedY = 0,
        TriggerHotkey = KeyBindingFactory.DefaultTriggerHotkey,
        EmergencyStopHotkey = KeyBindingFactory.DefaultEmergencyStopHotkey,
        RecordToggleHotkey = KeyBindingFactory.DefaultRecordToggleHotkey,
        RecordPauseHotkey = KeyBindingFactory.DefaultRecordPauseHotkey,
        RecordToggleHotkeyExplicitlyCleared = false,
        RecordPauseHotkeyExplicitlyCleared = false,
        OnlyWhenWindowFocused = false,
        LastTargetWindowProcessName = null,
        SoundOnToggle = true,
        MinimizeToTray = true,
        ActiveThemeId = ThemeService.DefaultThemeId,
        CustomThemes = new List<ThemeDefinition>(),
        Favourites = new List<FavouriteItem>(),
        Macros = new List<MacroDefinition>(),
        LastSelectedMacroId = null,
        LastMacroPlaybackMode = MacroPlaybackMode.Once,
        LastMacroRepeatCount = 3,
        LastMacroPlaybackSpeed = 1.0,
        RecordMouseInMacros = true,
        ReplayMouseAtRecordedPosition = false,
        MouseRecordMode = MouseRecordMode.ActionsOnly,
        MacroCoordinateMode = MacroCoordinateMode.ScreenAbsolute,
        RecordingCountdownEnabled = false,
        Platforms = new List<PlatformDefinition>(),
        Profiles = new List<GameProfile>(),
        PlatformAssociations = new List<ProfilePlatformAssociation>()
    };
}
