using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Pure formatter that produces high-contrast inspection details (button pressed, hold duration,
/// and gap/overlap timings) for Key, Keyboard, Mouse, and Macro presets.
/// </summary>
public static class PresetDetailFormatter
{
    public static SelectedPresetDetails BuildDetails(
        FavouriteItem item,
        MacroDefinition? linkedMacro = null,
        bool replayMousePositions = false,
        double? playbackSpeedOverride = null)
    {
        ArgumentNullException.ThrowIfNull(item);

        var details = item.Kind switch
        {
            FavouriteKind.KeyOnly => BuildKeyOnlyDetails(item),
            FavouriteKind.SpamPreset => BuildKeyboardPresetDetails(item),
            FavouriteKind.MousePreset => BuildMousePresetDetails(item),
            FavouriteKind.Macro => BuildMacroDetails(
                item.Name,
                linkedMacro,
                item.MacroPlaybackMode ?? linkedMacro?.DefaultPlaybackMode ?? MacroPlaybackMode.Once,
                item.MacroRepeatCount ?? linkedMacro?.DefaultRepeatCount ?? 1,
                replayMousePositions,
                playbackSpeedOverride ?? item.MacroPlaybackSpeed ?? linkedMacro?.DefaultPlaybackSpeed ?? 1.0),
            _ => BuildKeyOnlyDetails(item)
        };

        if (item.CustomTriggerHotkey is not null)
        {
            var triggerText = $"Start/Stop: {item.CustomTriggerHotkey.DisplayName}";
            var extraInfo = string.IsNullOrWhiteSpace(details.ExtraInfo)
                ? triggerText
                : $"{details.ExtraInfo} • {triggerText}";
            details = details with { ExtraInfo = extraInfo };
        }

        return details;
    }

    public static SelectedPresetDetails BuildMacroDetails(
        string displayName,
        MacroDefinition? macro,
        MacroPlaybackMode mode,
        int repeatCount,
        bool replayMousePositions,
        double playbackSpeed = 1.0)
    {
        var safeRepeat = Math.Max(1, repeatCount);
        var safeSpeed = MacroDefinition.ClampPlaybackSpeed(playbackSpeed);
        var modeBadge = mode switch
        {
            MacroPlaybackMode.RepeatCount => $"REPEAT {safeRepeat}×",
            MacroPlaybackMode.LoopUntilStopped => "LOOP UNTIL STOPPED",
            _ => "PLAY ONCE"
        };

        if (Math.Abs(safeSpeed - 1.0) > 0.001)
        {
            modeBadge = $"{modeBadge} • {safeSpeed:0.##}×";
        }

        if (macro is null || macro.Events.Count == 0)
        {
            return new SelectedPresetDetails(
                PresetName: displayName,
                KindBadge: "MACRO",
                Kind: FavouriteKind.Macro,
                PrimaryButtonLabel: "Macro",
                IsMousePrimary: false,
                ModeBadge: modeBadge,
                HoldSummary: "No recorded inputs",
                GapSummary: "Record a macro to inspect press durations and gaps",
                ExtraInfo: null,
                Steps: Array.Empty<PresetInputStep>());
        }

        var steps = BuildMacroSteps(macro.Events);
        var totalDuration = MacroDefinition.FormatDuration(macro.TotalDurationMs);
        var holdSummary = $"{steps.Count} {(steps.Count == 1 ? "input" : "inputs")} • Total {totalDuration}";

        string gapSummary;
        if (steps.Count <= 1)
        {
            gapSummary = "Single input";
        }
        else
        {
            var sequentialGaps = steps.Skip(1)
                .Where(s => s.GapBeforeMs.HasValue && s.GapBeforeMs.Value >= 0)
                .Select(s => s.GapBeforeMs!.Value)
                .ToList();
            var overlapCount = steps.Skip(1).Count(s => s.GapBeforeMs.HasValue && s.GapBeforeMs.Value < 0);

            if (sequentialGaps.Count > 0)
            {
                var minGap = sequentialGaps.Min();
                var maxGap = sequentialGaps.Max();
                var gapRange = minGap == maxGap
                    ? MacroDefinition.FormatDuration(minGap)
                    : $"{MacroDefinition.FormatDuration(minGap)} – {MacroDefinition.FormatDuration(maxGap)}";
                gapSummary = overlapCount > 0
                    ? $"Gaps: {gapRange} • {overlapCount} overlap{(overlapCount == 1 ? "" : "s")}"
                    : $"Gaps: {gapRange}";
            }
            else
            {
                gapSummary = $"{overlapCount} overlapping input{(overlapCount == 1 ? "" : "s")}";
            }
        }

        var hasMouseClicks = steps.Any(s => s.IsMouse);
        var hasPathOrScroll = macro.HasMousePathOrScroll;
        var hasWindowRelative = macro.Events.Any(e => e.IsWindowRelative);
        var extraParts = new List<string>();
        if (hasPathOrScroll)
        {
            extraParts.Add("Cursor path / scroll replay automatically");
        }
        else if (hasMouseClicks)
        {
            extraParts.Add(replayMousePositions
                ? "Mouse clicks replay at recorded screen coordinates"
                : "Mouse clicks replay at current cursor position");
        }

        if (hasWindowRelative)
        {
            extraParts.Add(string.IsNullOrWhiteSpace(macro.ReferenceWindowProcessName)
                ? "Window-relative coords"
                : $"Relative to {macro.ReferenceWindowProcessName}");
        }

        if (Math.Abs(safeSpeed - 1.0) > 0.001)
        {
            var scaledMs = (long)Math.Round(macro.TotalDurationMs / safeSpeed);
            extraParts.Add($"Scaled duration: {MacroDefinition.FormatDuration(scaledMs)} ({safeSpeed:0.##}×)");
        }

        var extraInfo = extraParts.Count > 0 ? string.Join(" • ", extraParts) : null;

        var primaryLabel = steps.Count == 1
            ? steps[0].InputLabel
            : $"{steps.Count} Steps";

        return new SelectedPresetDetails(
            PresetName: displayName,
            KindBadge: "MACRO",
            Kind: FavouriteKind.Macro,
            PrimaryButtonLabel: primaryLabel,
            IsMousePrimary: steps.Count == 1 && steps[0].IsMouse,
            ModeBadge: modeBadge,
            HoldSummary: holdSummary,
            GapSummary: gapSummary,
            ExtraInfo: extraInfo,
            Steps: steps);
    }

    public static IReadOnlyList<PresetInputStep> BuildMacroSteps(IReadOnlyList<MacroEvent> events)
    {
        if (events is null || events.Count == 0)
        {
            return Array.Empty<PresetInputStep>();
        }

        var extracted = MacroStepEditorService.ExtractEditableSteps(events);
        var results = new List<PresetInputStep>(extracted.Count);

        for (var i = 0; i < extracted.Count; i++)
        {
            var step = extracted[i];
            var kind = step.EffectiveStepKind;
            var isMouse = step.InputKind == MacroInputKind.Mouse;
            var buttonName = MouseButtonLabels.GetDisplayName(step.MouseButton ?? MouseButtonKind.Left);
            var relSuffix = step.IsWindowRelative ? " rel" : string.Empty;

            string label;
            string? positionText;
            string holdLabel;

            switch (kind)
            {
                case MacroStepKind.MouseDoubleClick:
                    label = $"{buttonName} (2×)";
                    positionText = $"({step.MouseX}, {step.MouseY}){relSuffix}";
                    holdLabel = $"Dbl {FormatCompactMs(step.HoldDurationMs)}";
                    break;

                case MacroStepKind.MouseDrag:
                    label = $"{buttonName.Replace(" Click", "")} Drag";
                    positionText = $"({step.MouseX}, {step.MouseY}) → ({step.EndMouseX ?? step.MouseX}, {step.EndMouseY ?? step.MouseY}){relSuffix}";
                    holdLabel = step.PathWaypoints is { Count: > 0 }
                        ? $"Drag {FormatCompactMs(step.HoldDurationMs)} ({step.PathWaypoints.Count} pts)"
                        : $"Drag {FormatCompactMs(step.HoldDurationMs)}";
                    break;

                case MacroStepKind.MouseScroll:
                {
                    var dir = step.IsHorizontalScroll
                        ? (step.ScrollDelta >= 0 ? "Scroll Right" : "Scroll Left")
                        : (step.ScrollDelta >= 0 ? "Scroll Up" : "Scroll Down");
                    var notches = Math.Max(1, Math.Abs(step.ScrollDelta) / MacroStepEditorService.DefaultWheelNotchDelta);
                    label = dir;
                    positionText = $"({step.MouseX}, {step.MouseY}){relSuffix}";
                    holdLabel = notches == 1 ? "1 notch" : $"{notches} notches";
                    break;
                }

                case MacroStepKind.MouseMove:
                {
                    var ptCount = step.PathWaypoints?.Count ?? 1;
                    label = ptCount > 1 ? $"Move Path ({ptCount} pts)" : "Move Cursor";
                    positionText = $"→ ({step.MouseX}, {step.MouseY}){relSuffix}";
                    holdLabel = ptCount > 1 ? $"Path {FormatCompactMs(step.HoldDurationMs)}" : "Instant";
                    break;
                }

                case MacroStepKind.MouseClick:
                    label = buttonName;
                    positionText = $"({step.MouseX}, {step.MouseY}){relSuffix}";
                    holdLabel = $"Held {FormatCompactMs(step.HoldDurationMs)}";
                    break;

                default:
                    label = step.Key?.DisplayName ?? "?";
                    positionText = null;
                    holdLabel = $"Held {FormatCompactMs(step.HoldDurationMs)}";
                    break;
            }

            long? gapBeforeMs = null;
            string? gapLabel = null;

            if (i == 0)
            {
                if (step.GapBeforeMs > 0)
                {
                    gapBeforeMs = step.GapBeforeMs;
                    gapLabel = $"Start delay: {FormatCompactMs(step.GapBeforeMs)}";
                }
            }
            else if (step.PreserveOverlap)
            {
                gapBeforeMs = -1;
                gapLabel = $"Overlap (+{FormatCompactMs(step.OverlapOffsetFromPrevStartMs)} after prev press)";
            }
            else
            {
                gapBeforeMs = step.GapBeforeMs;
                gapLabel = $"Gap: {FormatCompactMs(step.GapBeforeMs)}";
            }

            results.Add(new PresetInputStep(
                StepNumber: i + 1,
                InputLabel: label,
                IsMouse: isMouse,
                PositionText: positionText,
                HoldDurationMs: step.HoldDurationMs,
                HoldDurationLabel: holdLabel,
                GapBeforeMs: gapBeforeMs,
                GapLabel: gapLabel));
        }

        return results;
    }

    private static SelectedPresetDetails BuildKeyOnlyDetails(FavouriteItem item) => new(
        PresetName: item.Name,
        KindBadge: item.KindBadge,
        Kind: item.Kind,
        PrimaryButtonLabel: item.TargetKey?.DisplayName ?? "?",
        IsMousePrimary: false,
        ModeBadge: "KEY SHORTCUT",
        HoldSummary: "Loads target key into Keyboard mode",
        GapSummary: "Uses current Keyboard interval settings",
        ExtraInfo: null,
        Steps: Array.Empty<PresetInputStep>());

    private static SelectedPresetDetails BuildKeyboardPresetDetails(FavouriteItem item)
    {
        var keyLabel = item.TargetKey?.DisplayName ?? "?";
        var extraInfo = item.OnlyWhenWindowFocused && !string.IsNullOrWhiteSpace(item.TargetWindowProcessName)
            ? $"Focus target: {item.TargetWindowProcessName}"
            : null;

        if (item.HoldKey)
        {
            return new SelectedPresetDetails(
                PresetName: item.Name,
                KindBadge: item.KindBadge,
                Kind: item.Kind,
                PrimaryButtonLabel: keyLabel,
                IsMousePrimary: false,
                ModeBadge: "HOLD",
                HoldSummary: "Held continuously until stopped",
                GapSummary: "No repeat gap (continuous hold)",
                ExtraInfo: extraInfo,
                Steps: Array.Empty<PresetInputStep>());
        }

        var effectiveMs = IntervalCalculator.CalculateEffectiveIntervalMs(item.Minutes, item.Seconds, item.Milliseconds);
        var maxHold = Math.Max(5, effectiveMs - 5);
        var holdMs = Math.Clamp(effectiveMs / 4, 8, Math.Min(25, maxHold));
        var gapMs = Math.Max(0, effectiveMs - holdMs);
        var rangeText = FormatCycleRange(effectiveMs, item.RandomOffsetEnabled, item.RandomOffsetMs);

        return new SelectedPresetDetails(
            PresetName: item.Name,
            KindBadge: item.KindBadge,
            Kind: item.Kind,
            PrimaryButtonLabel: keyLabel,
            IsMousePrimary: false,
            ModeBadge: "REPEAT",
            HoldSummary: $"Held ~{FormatCompactMs(holdMs)} per press",
            GapSummary: $"Gap ~{FormatCompactMs(gapMs)} • Cycle: {rangeText}",
            ExtraInfo: extraInfo,
            Steps: Array.Empty<PresetInputStep>());
    }

    private static SelectedPresetDetails BuildMousePresetDetails(FavouriteItem item)
    {
        var buttonName = MouseButtonLabels.GetDisplayName(item.MouseButton ?? MouseButtonKind.Left);
        var posText = item.UseFixedMousePosition
            ? $"Fixed position: ({item.FixedMouseX}, {item.FixedMouseY})"
            : "At current cursor position";
        var focusText = item.OnlyWhenWindowFocused && !string.IsNullOrWhiteSpace(item.TargetWindowProcessName)
            ? $" • Focus: {item.TargetWindowProcessName}"
            : string.Empty;
        var extraInfo = $"{posText}{focusText}";

        if (item.MouseClickType == MouseClickType.Hold)
        {
            return new SelectedPresetDetails(
                PresetName: item.Name,
                KindBadge: item.KindBadge,
                Kind: item.Kind,
                PrimaryButtonLabel: buttonName,
                IsMousePrimary: true,
                ModeBadge: "HOLD",
                HoldSummary: "Held continuously until stopped",
                GapSummary: "No repeat gap (continuous hold)",
                ExtraInfo: extraInfo,
                Steps: Array.Empty<PresetInputStep>());
        }

        var effectiveMs = IntervalCalculator.CalculateEffectiveIntervalMs(item.Minutes, item.Seconds, item.Milliseconds);
        var rangeText = FormatCycleRange(effectiveMs, item.RandomOffsetEnabled, item.RandomOffsetMs);

        if (item.MouseClickType == MouseClickType.Double)
        {
            var doubleHoldMs = Math.Clamp(effectiveMs / 8, 5, 12);
            var innerGapMs = Math.Clamp(effectiveMs / 4, 8, 25);
            return new SelectedPresetDetails(
                PresetName: item.Name,
                KindBadge: item.KindBadge,
                Kind: item.Kind,
                PrimaryButtonLabel: buttonName,
                IsMousePrimary: true,
                ModeBadge: "DOUBLE CLICK",
                HoldSummary: $"2× ~{FormatCompactMs(doubleHoldMs)} hold (inner gap ~{FormatCompactMs(innerGapMs)})",
                GapSummary: $"Cycle: {rangeText}",
                ExtraInfo: extraInfo,
                Steps: Array.Empty<PresetInputStep>());
        }

        var maxHold = Math.Max(5, effectiveMs - 5);
        var holdMs = Math.Clamp(effectiveMs / 4, 8, Math.Min(25, maxHold));
        var gapMs = Math.Max(0, effectiveMs - holdMs);

        return new SelectedPresetDetails(
            PresetName: item.Name,
            KindBadge: item.KindBadge,
            Kind: item.Kind,
            PrimaryButtonLabel: buttonName,
            IsMousePrimary: true,
            ModeBadge: "SINGLE CLICK",
            HoldSummary: $"Held ~{FormatCompactMs(holdMs)} per click",
            GapSummary: $"Gap ~{FormatCompactMs(gapMs)} • Cycle: {rangeText}",
            ExtraInfo: extraInfo,
            Steps: Array.Empty<PresetInputStep>());
    }

    private static string FormatCycleRange(int effectiveMs, bool offsetEnabled, int offsetMs)
    {
        var (minMs, maxMs) = IntervalCalculator.CalculateEffectiveRange(effectiveMs, offsetEnabled, offsetMs);
        return minMs == maxMs
            ? FormatCompactMs(minMs)
            : $"{FormatCompactMs(minMs)} – {FormatCompactMs(maxMs)}";
    }

    private static string FormatCompactMs(long totalMs)
    {
        if (totalMs < 1000)
        {
            return $"{totalMs} ms";
        }

        var ts = TimeSpan.FromMilliseconds(totalMs);
        if (ts.TotalMinutes >= 1)
        {
            return $"{(int)ts.TotalMinutes}m {ts.Seconds}s {ts.Milliseconds}ms";
        }

        return ts.Milliseconds > 0
            ? $"{ts.Seconds}.{ts.Milliseconds:D3} s"
            : $"{ts.Seconds} s";
    }
}
