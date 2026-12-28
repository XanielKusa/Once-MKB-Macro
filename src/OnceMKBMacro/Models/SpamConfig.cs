namespace OnceMKBMacro.Models;

/// <summary>
/// Immutable configuration snapshot used by the spam engine while running.
/// </summary>
public sealed record SpamConfig(
    KeyBinding TargetKey,
    int BaseIntervalMs,
    bool RandomOffsetEnabled,
    int RandomOffsetMs,
    bool OnlyWhenWindowFocused,
    WindowInfo? TargetWindow,
    bool HoldKey = false);
