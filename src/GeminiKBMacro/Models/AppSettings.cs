using GeminiKBMacro.Services;

namespace GeminiKBMacro.Models;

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
    public bool OnlyWhenWindowFocused { get; set; }
    public string? LastTargetWindowProcessName { get; set; }
    public bool SoundOnToggle { get; set; } = true;
    public bool MinimizeToTray { get; set; } = true;

    // Favourites & Macros
    public List<FavouriteItem> Favourites { get; set; } = new();
    public List<MacroDefinition> Macros { get; set; } = new();
    public string? LastSelectedMacroId { get; set; }
    public MacroPlaybackMode LastMacroPlaybackMode { get; set; } = MacroPlaybackMode.Once;
    public int LastMacroRepeatCount { get; set; } = 3;
    public bool RecordMouseInMacros { get; set; } = true;
    public bool ReplayMouseAtRecordedPosition { get; set; }

    public static AppSettings CreateDefault() => new()
    {
        SchemaVersion = 1,
        TargetKey = KeyBindingFactory.DefaultTargetKey,
        Minutes = 0,
        Seconds = 0,
        Milliseconds = 100,
        RandomOffsetEnabled = false,
        RandomOffsetMs = 15,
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
        OnlyWhenWindowFocused = false,
        LastTargetWindowProcessName = null,
        SoundOnToggle = true,
        MinimizeToTray = true,
        Favourites = new List<FavouriteItem>(),
        Macros = new List<MacroDefinition>(),
        LastSelectedMacroId = null,
        LastMacroPlaybackMode = MacroPlaybackMode.Once,
        LastMacroRepeatCount = 3,
        RecordMouseInMacros = true,
        ReplayMouseAtRecordedPosition = false
    };
}
