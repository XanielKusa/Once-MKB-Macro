namespace OnceMKBMacro.Models;

/// <summary>
/// Describes the physical keyboard keys, mouse buttons, and scroll actions used by a preset.
/// </summary>
public sealed record PresetInputFootprint(
    IReadOnlyList<KeyBinding> KeyboardKeys,
    IReadOnlySet<MouseButtonKind> MouseButtons,
    bool UsesVerticalScroll = false,
    bool UsesHorizontalScroll = false);

/// <summary>
/// Describes an overlap conflict between one or more existing presets and an incoming preset.
/// </summary>
public sealed record PresetOverlapConflict(
    IReadOnlyList<FavouriteItem> ExistingPresets,
    FavouriteItem IncomingPreset,
    IReadOnlyList<string> OverlappingInputLabels,
    string ContextDescription);

/// <summary>
/// User decision when resolving an overlapping preset conflict.
/// </summary>
public enum PresetOverlapChoice
{
    KeepExisting,
    KeepIncoming,
    KeepNone
}
