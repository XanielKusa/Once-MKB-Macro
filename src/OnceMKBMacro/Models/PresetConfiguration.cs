using OnceMKBMacro.Services;

namespace OnceMKBMacro.Models;

/// <summary>
/// Keyboard auto-spammer configuration for either General mode or a reusable GameProfile.
/// </summary>
public sealed class KeyboardPresetConfig
{
    public KeyBinding? TargetKey { get; set; }
    public int Minutes { get; set; }
    public int Seconds { get; set; }
    public int Milliseconds { get; set; } = 100;
    public bool RandomOffsetEnabled { get; set; }
    public int RandomOffsetMs { get; set; } = 15;
    public bool HoldKey { get; set; }

    public static KeyboardPresetConfig CreateDefault() => new()
    {
        TargetKey = KeyBindingFactory.DefaultTargetKey,
        Minutes = 0,
        Seconds = 0,
        Milliseconds = 100,
        RandomOffsetEnabled = false,
        RandomOffsetMs = 15,
        HoldKey = false
    };

    public KeyboardPresetConfig Clone() => new()
    {
        TargetKey = TargetKey is null
            ? null
            : new KeyBinding(TargetKey.VirtualKey, TargetKey.ScanCode, TargetKey.IsExtended, TargetKey.DisplayName),
        Minutes = Minutes,
        Seconds = Seconds,
        Milliseconds = Milliseconds,
        RandomOffsetEnabled = RandomOffsetEnabled,
        RandomOffsetMs = RandomOffsetMs,
        HoldKey = HoldKey
    };
}

/// <summary>
/// Separate mouse auto-clicker configuration for either General mode or a reusable GameProfile.
/// </summary>
public sealed class MousePresetConfig
{
    public MouseButtonKind MouseButton { get; set; } = MouseButtonKind.Left;
    public MouseClickType MouseClickType { get; set; } = MouseClickType.Single;
    public int Minutes { get; set; }
    public int Seconds { get; set; }
    public int Milliseconds { get; set; } = 100;
    public bool RandomOffsetEnabled { get; set; }
    public int RandomOffsetMs { get; set; } = 15;
    public bool UseFixedPosition { get; set; }
    public int FixedX { get; set; }
    public int FixedY { get; set; }

    public static MousePresetConfig CreateDefault() => new()
    {
        MouseButton = MouseButtonKind.Left,
        MouseClickType = MouseClickType.Single,
        Minutes = 0,
        Seconds = 0,
        Milliseconds = 100,
        RandomOffsetEnabled = false,
        RandomOffsetMs = 15,
        UseFixedPosition = false,
        FixedX = 0,
        FixedY = 0
    };

    public MousePresetConfig Clone() => new()
    {
        MouseButton = MouseButton,
        MouseClickType = MouseClickType,
        Minutes = Minutes,
        Seconds = Seconds,
        Milliseconds = Milliseconds,
        RandomOffsetEnabled = RandomOffsetEnabled,
        RandomOffsetMs = RandomOffsetMs,
        UseFixedPosition = UseFixedPosition,
        FixedX = FixedX,
        FixedY = FixedY
    };
}

/// <summary>
/// Macro library and playback preferences for either General mode or a reusable GameProfile.
/// </summary>
public sealed class MacroPresetConfig
{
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

    public static MacroPresetConfig CreateDefault() => new()
    {
        Macros = new List<MacroDefinition>(),
        LastSelectedMacroId = null,
        LastMacroPlaybackMode = MacroPlaybackMode.Once,
        LastMacroRepeatCount = 3,
        LastMacroPlaybackSpeed = 1.0,
        RecordMouseInMacros = true,
        ReplayMouseAtRecordedPosition = false,
        MouseRecordMode = MouseRecordMode.ActionsOnly,
        MacroCoordinateMode = MacroCoordinateMode.ScreenAbsolute,
        RecordingCountdownEnabled = false
    };

    public MacroPresetConfig Clone(IReadOnlyDictionary<string, string>? macroIdRemap = null) => new()
    {
        Macros = Macros.Select(m => CloneMacro(m, macroIdRemap)).ToList(),
        LastSelectedMacroId = LastSelectedMacroId is not null &&
                              macroIdRemap is not null &&
                              macroIdRemap.TryGetValue(LastSelectedMacroId, out var mapped)
            ? mapped
            : LastSelectedMacroId,
        LastMacroPlaybackMode = LastMacroPlaybackMode,
        LastMacroRepeatCount = LastMacroRepeatCount,
        LastMacroPlaybackSpeed = MacroDefinition.ClampPlaybackSpeed(LastMacroPlaybackSpeed),
        RecordMouseInMacros = RecordMouseInMacros,
        ReplayMouseAtRecordedPosition = ReplayMouseAtRecordedPosition,
        MouseRecordMode = MouseRecordMode,
        MacroCoordinateMode = MacroCoordinateMode,
        RecordingCountdownEnabled = RecordingCountdownEnabled
    };

    internal static MacroDefinition CloneMacro(
        MacroDefinition source,
        IReadOnlyDictionary<string, string>? macroIdRemap = null)
    {
        var id = macroIdRemap is not null && macroIdRemap.TryGetValue(source.Id, out var mappedId)
            ? mappedId
            : source.Id;

        return new MacroDefinition
        {
            Id = id,
            Name = source.Name,
            DefaultPlaybackMode = source.DefaultPlaybackMode,
            DefaultRepeatCount = source.DefaultRepeatCount,
            DefaultPlaybackSpeed = MacroDefinition.ClampPlaybackSpeed(source.DefaultPlaybackSpeed),
            CoordinateMode = source.CoordinateMode,
            ReferenceWindowProcessName = source.ReferenceWindowProcessName,
            CreatedUtc = source.CreatedUtc,
            Events = source.Events.Select(ev => ev with
            {
                Key = ev.Key is null
                    ? null
                    : new KeyBinding(ev.Key.VirtualKey, ev.Key.ScanCode, ev.Key.IsExtended, ev.Key.DisplayName)
            }).ToList()
        };
    }
}

/// <summary>
/// Focus-gating preference for a preset configuration.
/// </summary>
public sealed class FocusPresetConfig
{
    public bool OnlyWhenWindowFocused { get; set; }
    public string? TargetWindowProcessName { get; set; }

    public static FocusPresetConfig CreateDefault() => new()
    {
        OnlyWhenWindowFocused = false,
        TargetWindowProcessName = null
    };

    public FocusPresetConfig Clone() => new()
    {
        OnlyWhenWindowFocused = OnlyWhenWindowFocused,
        TargetWindowProcessName = TargetWindowProcessName
    };
}

/// <summary>
/// Complete, self-contained preset configuration (keyboard, mouse, macros, favourites, and focus gating).
/// Used both for General settings and for reusable GameProfile presets.
/// </summary>
public sealed class PresetConfiguration
{
    public KeyboardPresetConfig Keyboard { get; set; } = KeyboardPresetConfig.CreateDefault();
    public MousePresetConfig Mouse { get; set; } = MousePresetConfig.CreateDefault();
    public MacroPresetConfig Macro { get; set; } = MacroPresetConfig.CreateDefault();
    public List<FavouriteItem> Favourites { get; set; } = new();
    public FocusPresetConfig Focus { get; set; } = FocusPresetConfig.CreateDefault();

    public static PresetConfiguration CreateDefault() => new()
    {
        Keyboard = KeyboardPresetConfig.CreateDefault(),
        Mouse = MousePresetConfig.CreateDefault(),
        Macro = MacroPresetConfig.CreateDefault(),
        Favourites = new List<FavouriteItem>(),
        Focus = FocusPresetConfig.CreateDefault()
    };

    public PresetConfiguration Clone(bool regenerateIds = false)
    {
        Dictionary<string, string>? macroIdMap = null;
        if (regenerateIds)
        {
            macroIdMap = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var macro in Macro.Macros)
            {
                macroIdMap[macro.Id] = Guid.NewGuid().ToString("N");
            }
        }

        return new PresetConfiguration
        {
            Keyboard = Keyboard.Clone(),
            Mouse = Mouse.Clone(),
            Macro = Macro.Clone(macroIdMap),
            Favourites = Favourites.Select(f => CloneFavourite(f, regenerateIds, macroIdMap)).ToList(),
            Focus = Focus.Clone()
        };
    }

    internal static FavouriteItem CloneFavourite(
        FavouriteItem source,
        bool regenerateIds = false,
        IReadOnlyDictionary<string, string>? macroIdMap = null)
    {
        var mappedMacroId = source.MacroId;
        if (mappedMacroId is not null && macroIdMap is not null && macroIdMap.TryGetValue(mappedMacroId, out var newMacroId))
        {
            mappedMacroId = newMacroId;
        }

        return new FavouriteItem
        {
            Id = regenerateIds ? Guid.NewGuid().ToString("N") : source.Id,
            Name = source.Name,
            Kind = source.Kind,
            TargetKey = source.TargetKey is null
                ? null
                : new KeyBinding(source.TargetKey.VirtualKey, source.TargetKey.ScanCode, source.TargetKey.IsExtended, source.TargetKey.DisplayName),
            Minutes = source.Minutes,
            Seconds = source.Seconds,
            Milliseconds = source.Milliseconds,
            RandomOffsetEnabled = source.RandomOffsetEnabled,
            RandomOffsetMs = source.RandomOffsetMs,
            HoldKey = source.HoldKey,
            OnlyWhenWindowFocused = source.OnlyWhenWindowFocused,
            TargetWindowProcessName = source.TargetWindowProcessName,
            MouseButton = source.MouseButton,
            MouseClickType = source.MouseClickType,
            UseFixedMousePosition = source.UseFixedMousePosition,
            FixedMouseX = source.FixedMouseX,
            FixedMouseY = source.FixedMouseY,
            MacroId = mappedMacroId,
            MacroPlaybackMode = source.MacroPlaybackMode,
            MacroRepeatCount = source.MacroRepeatCount,
            MacroPlaybackSpeed = source.MacroPlaybackSpeed,
            MacroSummary = source.MacroSummary,
            CustomTriggerHotkey = source.CustomTriggerHotkey is null
                ? null
                : new KeyBinding(
                    source.CustomTriggerHotkey.VirtualKey,
                    source.CustomTriggerHotkey.ScanCode,
                    source.CustomTriggerHotkey.IsExtended,
                    source.CustomTriggerHotkey.DisplayName)
        };
    }
}
