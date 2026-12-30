using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Pure helper methods for building and validating favourite items without UI dependencies.
/// </summary>
public static class FavouritePresetHelper
{
    public static FavouriteItem CreateKeyFavourite(
        string? customName,
        KeyBinding targetKey,
        KeyBinding? customTriggerHotkey = null)
    {
        ArgumentNullException.ThrowIfNull(targetKey);

        var name = string.IsNullOrWhiteSpace(customName)
            ? $"Key: {targetKey.DisplayName}"
            : customName.Trim();

        return new FavouriteItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = FavouriteKind.KeyOnly,
            TargetKey = targetKey,
            CustomTriggerHotkey = customTriggerHotkey
        };
    }

    public static FavouriteItem CreateSpamPresetFavourite(
        string? customName,
        KeyBinding targetKey,
        int minutes,
        int seconds,
        int milliseconds,
        bool randomOffsetEnabled,
        int randomOffsetMs,
        bool onlyWhenWindowFocused,
        string? targetWindowProcessName,
        bool holdKey = false,
        KeyBinding? customTriggerHotkey = null)
    {
        ArgumentNullException.ThrowIfNull(targetKey);

        var safeMin = Math.Max(0, minutes);
        var safeSec = Math.Max(0, seconds);
        var safeMs = Math.Max(0, milliseconds);
        var safeOffset = Math.Max(0, randomOffsetMs);

        string name;
        if (!string.IsNullOrWhiteSpace(customName))
        {
            name = customName.Trim();
        }
        else if (holdKey)
        {
            name = $"{targetKey.DisplayName} • Hold";
        }
        else
        {
            var effectiveMs = IntervalCalculator.CalculateEffectiveIntervalMs(safeMin, safeSec, safeMs);
            var offsetPart = randomOffsetEnabled && safeOffset > 0 ? $" ±{safeOffset} ms" : string.Empty;
            name = $"{targetKey.DisplayName} • {effectiveMs} ms{offsetPart}";
        }

        return new FavouriteItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = FavouriteKind.SpamPreset,
            TargetKey = targetKey,
            Minutes = safeMin,
            Seconds = safeSec,
            Milliseconds = safeMs,
            RandomOffsetEnabled = randomOffsetEnabled,
            RandomOffsetMs = safeOffset,
            HoldKey = holdKey,
            OnlyWhenWindowFocused = onlyWhenWindowFocused,
            TargetWindowProcessName = string.IsNullOrWhiteSpace(targetWindowProcessName)
                ? null
                : targetWindowProcessName.Trim(),
            CustomTriggerHotkey = customTriggerHotkey
        };
    }

    public static FavouriteItem CreateMousePresetFavourite(
        string? customName,
        MouseButtonKind button,
        MouseClickType clickType,
        bool useFixedPosition,
        int fixedX,
        int fixedY,
        int minutes,
        int seconds,
        int milliseconds,
        bool randomOffsetEnabled,
        int randomOffsetMs,
        bool onlyWhenWindowFocused,
        string? targetWindowProcessName,
        KeyBinding? customTriggerHotkey = null)
    {
        var safeMin = Math.Max(0, minutes);
        var safeSec = Math.Max(0, seconds);
        var safeMs = Math.Max(0, milliseconds);
        var safeOffset = Math.Max(0, randomOffsetMs);

        string name;
        if (!string.IsNullOrWhiteSpace(customName))
        {
            name = customName.Trim();
        }
        else if (clickType == MouseClickType.Hold)
        {
            var buttonName = MouseButtonLabels.GetDisplayName(button);
            name = $"{buttonName} • Hold";
        }
        else
        {
            var buttonName = MouseButtonLabels.GetDisplayName(button);
            var effectiveMs = IntervalCalculator.CalculateEffectiveIntervalMs(safeMin, safeSec, safeMs);
            var offsetPart = randomOffsetEnabled && safeOffset > 0 ? $" ±{safeOffset} ms" : string.Empty;
            name = $"{buttonName} • {effectiveMs} ms{offsetPart}";
        }

        return new FavouriteItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = FavouriteKind.MousePreset,
            MouseButton = button,
            MouseClickType = clickType,
            UseFixedMousePosition = useFixedPosition,
            FixedMouseX = fixedX,
            FixedMouseY = fixedY,
            Minutes = safeMin,
            Seconds = safeSec,
            Milliseconds = safeMs,
            RandomOffsetEnabled = randomOffsetEnabled,
            RandomOffsetMs = safeOffset,
            OnlyWhenWindowFocused = onlyWhenWindowFocused,
            TargetWindowProcessName = string.IsNullOrWhiteSpace(targetWindowProcessName)
                ? null
                : targetWindowProcessName.Trim(),
            CustomTriggerHotkey = customTriggerHotkey
        };
    }

    public static FavouriteItem CreateMacroFavourite(
        string? customName,
        MacroDefinition macro,
        MacroPlaybackMode mode,
        int repeatCount,
        KeyBinding? customTriggerHotkey = null,
        double? playbackSpeed = null)
    {
        ArgumentNullException.ThrowIfNull(macro);

        var name = string.IsNullOrWhiteSpace(customName)
            ? macro.Name
            : customName.Trim();

        return new FavouriteItem
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Kind = FavouriteKind.Macro,
            MacroId = macro.Id,
            MacroPlaybackMode = mode,
            MacroRepeatCount = Math.Max(1, repeatCount),
            MacroPlaybackSpeed = playbackSpeed.HasValue ? MacroDefinition.ClampPlaybackSpeed(playbackSpeed.Value) : null,
            MacroSummary = macro.Summary,
            CustomTriggerHotkey = customTriggerHotkey
        };
    }

    public static (bool IsValid, string? ErrorMessage) ValidateFavouriteLoad(
        FavouriteItem item,
        KeyBinding currentTriggerHotkey,
        KeyBinding currentEmergencyStopHotkey)
    {
        ArgumentNullException.ThrowIfNull(item);

        if (item.Kind == FavouriteKind.Macro)
        {
            return string.IsNullOrWhiteSpace(item.MacroId)
                ? (false, $"Macro favourite '{item.Name}' does not reference a valid macro.")
                : (true, null);
        }

        if (item.Kind == FavouriteKind.MousePreset)
        {
            return item.MouseButton.HasValue
                ? (true, null)
                : (false, $"Mouse favourite '{item.Name}' does not specify a mouse button.");
        }

        if (item.TargetKey is null)
        {
            return (false, $"Favourite '{item.Name}' does not have a valid target key.");
        }

        var effectiveTrigger = item.CustomTriggerHotkey ?? currentTriggerHotkey;
        return KeyConflictValidator.ValidateCandidate(
            KeyAssignmentRole.TargetKey,
            item.TargetKey,
            item.TargetKey,
            effectiveTrigger,
            currentEmergencyStopHotkey);
    }
}
