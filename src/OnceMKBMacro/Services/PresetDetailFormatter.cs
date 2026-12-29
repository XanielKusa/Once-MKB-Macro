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
        bool replayMousePositions = false)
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
                replayMousePositions),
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
        bool replayMousePositions)
    {
        var safeRepeat = Math.Max(1, repeatCount);
        var modeBadge = mode switch
        {
            MacroPlaybackMode.RepeatCount => $"REPEAT {safeRepeat}×",
            MacroPlaybackMode.LoopUntilStopped => "LOOP UNTIL STOPPED",
            _ => "PLAY ONCE"
        };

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
        var extraInfo = hasMouseClicks
            ? (replayMousePositions
                ? "Mouse clicks replay at recorded screen coordinates"
                : "Mouse clicks replay at current cursor position")
            : null;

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

        var rawSteps = new List<RawStep>();
        long timelineMs = 0;

        foreach (var ev in events)
        {
            timelineMs += Math.Max(0, ev.DelayFromPreviousMs);

            if (ev.Action == MacroKeyAction.Down)
            {
                var isMouse = ev.InputKind == MacroInputKind.Mouse;
                var label = isMouse
                    ? MouseButtonLabels.GetDisplayName(ev.MouseButton ?? MouseButtonKind.Left)
                    : (ev.Key?.DisplayName ?? "?");
                var posText = isMouse ? $"({ev.MouseX}, {ev.MouseY})" : null;

                rawSteps.Add(new RawStep
                {
                    InputKind = ev.InputKind,
                    Key = ev.Key,
                    MouseButton = ev.MouseButton,
                    Label = label,
                    IsMouse = isMouse,
                    PositionText = posText,
                    StartMs = timelineMs,
                    EndMs = null
                });
            }
            else if (ev.Action == MacroKeyAction.Up)
            {
                // Pair with the earliest still-open matching press event.
                for (var i = 0; i < rawSteps.Count; i++)
                {
                    var candidate = rawSteps[i];
                    if (candidate.EndMs.HasValue)
                    {
                        continue;
                    }

                    var matches = ev.InputKind == MacroInputKind.Mouse
                        ? candidate.InputKind == MacroInputKind.Mouse && candidate.MouseButton == ev.MouseButton
                        : candidate.InputKind == MacroInputKind.Keyboard &&
                          candidate.Key is not null &&
                          candidate.Key.MatchesPhysicalKey(ev.Key);

                    if (matches)
                    {
                        candidate.EndMs = timelineMs;
                        break;
                    }
                }
            }
        }

        var finalTimelineMs = timelineMs;
        var results = new List<PresetInputStep>(rawSteps.Count);

        for (var i = 0; i < rawSteps.Count; i++)
        {
            var current = rawSteps[i];
            var effectiveEndMs = current.EndMs ?? finalTimelineMs;
            var holdMs = Math.Max(0, effectiveEndMs - current.StartMs);
            var holdLabel = current.EndMs.HasValue
                ? $"Held {FormatCompactMs(holdMs)}"
                : $"Held ~{FormatCompactMs(holdMs)}";

            long? gapBeforeMs = null;
            string? gapLabel = null;

            if (i == 0)
            {
                if (current.StartMs > 0)
                {
                    gapBeforeMs = current.StartMs;
                    gapLabel = $"Start delay: {FormatCompactMs(current.StartMs)}";
                }
            }
            else
            {
                var prev = rawSteps[i - 1];
                var prevEndMs = prev.EndMs ?? prev.StartMs;
                var diff = current.StartMs - prevEndMs;
                gapBeforeMs = diff;

                if (diff < 0)
                {
                    var sincePrevDown = Math.Max(0, current.StartMs - prev.StartMs);
                    gapLabel = $"Overlap (+{FormatCompactMs(sincePrevDown)} after prev press)";
                }
                else
                {
                    gapLabel = $"Gap: {FormatCompactMs(diff)}";
                }
            }

            results.Add(new PresetInputStep(
                StepNumber: i + 1,
                InputLabel: current.Label,
                IsMouse: current.IsMouse,
                PositionText: current.PositionText,
                HoldDurationMs: holdMs,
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

    private sealed class RawStep
    {
        public MacroInputKind InputKind { get; init; }
        public KeyBinding? Key { get; init; }
        public MouseButtonKind? MouseButton { get; init; }
        public string Label { get; init; } = string.Empty;
        public bool IsMouse { get; init; }
        public string? PositionText { get; init; }
        public long StartMs { get; init; }
        public long? EndMs { get; set; }
    }
}
