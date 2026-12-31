using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Detects overlapping physical keys, mouse buttons, and scroll actions across presets
/// so non-overlapping presets can run simultaneously while conflicts are strictly blocked.
/// </summary>
public static class PresetOverlapDetector
{
    public static PresetInputFootprint ExtractFootprint(
        FavouriteItem favourite,
        IEnumerable<MacroDefinition> savedMacros)
    {
        ArgumentNullException.ThrowIfNull(favourite);
        ArgumentNullException.ThrowIfNull(savedMacros);

        var keyboardKeys = new List<KeyBinding>();
        var mouseButtons = new HashSet<MouseButtonKind>();
        var usesVerticalScroll = false;
        var usesHorizontalScroll = false;

        switch (favourite.Kind)
        {
            case FavouriteKind.KeyOnly:
            case FavouriteKind.SpamPreset:
                if (favourite.TargetKey is not null)
                {
                    keyboardKeys.Add(favourite.TargetKey);
                }
                break;

            case FavouriteKind.MousePreset:
                mouseButtons.Add(favourite.MouseButton ?? MouseButtonKind.Left);
                break;

            case FavouriteKind.Macro:
                if (!string.IsNullOrWhiteSpace(favourite.MacroId))
                {
                    var macro = savedMacros.FirstOrDefault(m => m.Id == favourite.MacroId);
                    if (macro is not null)
                    {
                        foreach (var ev in macro.Events)
                        {
                            if (ev.InputKind == MacroInputKind.Mouse)
                            {
                                if (ev.Action == MacroKeyAction.ScrollVertical)
                                {
                                    usesVerticalScroll = true;
                                }
                                else if (ev.Action == MacroKeyAction.ScrollHorizontal)
                                {
                                    usesHorizontalScroll = true;
                                }
                                else if (ev.MouseButton.HasValue &&
                                         ev.Action is MacroKeyAction.Down or MacroKeyAction.Up)
                                {
                                    mouseButtons.Add(ev.MouseButton.Value);
                                }
                            }
                            else if (ev.Key is not null && !keyboardKeys.Any(k => k.MatchesPhysicalKey(ev.Key)))
                            {
                                keyboardKeys.Add(ev.Key);
                            }
                        }
                    }
                }
                break;
        }

        return new PresetInputFootprint(keyboardKeys, mouseButtons, usesVerticalScroll, usesHorizontalScroll);
    }

    public static IReadOnlyList<string> GetOverlappingInputLabels(
        PresetInputFootprint first,
        PresetInputFootprint second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);

        var labels = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var firstKey in first.KeyboardKeys)
        {
            if (second.KeyboardKeys.Any(k => k.MatchesPhysicalKey(firstKey)))
            {
                if (seen.Add(firstKey.DisplayName))
                {
                    labels.Add(firstKey.DisplayName);
                }
            }
        }

        foreach (var button in first.MouseButtons)
        {
            if (second.MouseButtons.Contains(button))
            {
                var label = MouseButtonLabels.GetDisplayName(button);
                if (seen.Add(label))
                {
                    labels.Add(label);
                }
            }
        }

        if (first.UsesVerticalScroll && second.UsesVerticalScroll && seen.Add("Vertical Scroll"))
        {
            labels.Add("Vertical Scroll");
        }

        if (first.UsesHorizontalScroll && second.UsesHorizontalScroll && seen.Add("Horizontal Scroll"))
        {
            labels.Add("Horizontal Scroll");
        }

        return labels;
    }

    public static PresetOverlapConflict? FindConflict(
        IEnumerable<FavouriteItem> existingPresets,
        FavouriteItem incomingPreset,
        IEnumerable<MacroDefinition> savedMacros,
        string contextDescription)
    {
        ArgumentNullException.ThrowIfNull(existingPresets);
        ArgumentNullException.ThrowIfNull(incomingPreset);
        ArgumentNullException.ThrowIfNull(savedMacros);

        var macrosList = savedMacros as IReadOnlyCollection<MacroDefinition> ?? savedMacros.ToList();
        var incomingFootprint = ExtractFootprint(incomingPreset, macrosList);

        var conflictingExisting = new List<FavouriteItem>();
        var combinedLabels = new List<string>();
        var seenLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var existing in existingPresets)
        {
            if (existing is null || existing.Id == incomingPreset.Id)
            {
                continue;
            }

            if (conflictingExisting.Any(e => e.Id == existing.Id))
            {
                continue;
            }

            var existingFootprint = ExtractFootprint(existing, macrosList);
            var overlaps = GetOverlappingInputLabels(existingFootprint, incomingFootprint);
            if (overlaps.Count > 0)
            {
                conflictingExisting.Add(existing);
                foreach (var label in overlaps)
                {
                    if (seenLabels.Add(label))
                    {
                        combinedLabels.Add(label);
                    }
                }
            }
        }

        if (conflictingExisting.Count == 0)
        {
            return null;
        }

        return new PresetOverlapConflict(
            conflictingExisting,
            incomingPreset,
            combinedLabels,
            contextDescription);
    }
}
