using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Editable representation of a single paired Down/Up press inside a macro sequence.
/// </summary>
public sealed record MacroStepData(
    MacroInputKind InputKind,
    KeyBinding? Key,
    MouseButtonKind? MouseButton,
    int MouseX,
    int MouseY,
    long HoldDurationMs,
    long GapBeforeMs,
    bool PreserveOverlap = false,
    long OverlapOffsetFromPrevStartMs = 0);

/// <summary>
/// Pure service for decomposing recorded macro events into editable press/gap steps,
/// enforcing the 0–60 second gap limit, and rebuilding ordered MacroEvent sequences.
/// </summary>
public static class MacroStepEditorService
{
    public const int MaxGapSeconds = 60;
    public const long MaxGapMs = 60_000L;

    public static long ClampGapMs(int seconds, int milliseconds)
    {
        var safeSeconds = Math.Max(0L, seconds);
        var safeMs = Math.Max(0L, milliseconds);
        var total = (safeSeconds * 1000L) + safeMs;
        return Math.Clamp(total, 0L, MaxGapMs);
    }

    public static (int Seconds, int Milliseconds) SplitGapMs(long gapMs)
    {
        var clamped = Math.Clamp(gapMs, 0L, MaxGapMs);
        var seconds = (int)(clamped / 1000L);
        var ms = (int)(clamped % 1000L);
        return (seconds, ms);
    }

    public static List<MacroStepData> ExtractEditableSteps(IReadOnlyList<MacroEvent> events)
    {
        if (events is null || events.Count == 0)
        {
            return new List<MacroStepData>();
        }

        var rawSteps = new List<RawStep>();
        long timelineMs = 0;

        foreach (var ev in events)
        {
            timelineMs += Math.Max(0, ev.DelayFromPreviousMs);

            if (ev.Action == MacroKeyAction.Down)
            {
                rawSteps.Add(new RawStep
                {
                    InputKind = ev.InputKind,
                    Key = ev.Key,
                    MouseButton = ev.MouseButton,
                    MouseX = ev.MouseX,
                    MouseY = ev.MouseY,
                    StartMs = timelineMs,
                    EndMs = null
                });
            }
            else if (ev.Action == MacroKeyAction.Up)
            {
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
        var results = new List<MacroStepData>(rawSteps.Count);

        for (var i = 0; i < rawSteps.Count; i++)
        {
            var current = rawSteps[i];
            var effectiveEndMs = current.EndMs ?? finalTimelineMs;
            var holdMs = Math.Max(1L, effectiveEndMs - current.StartMs);

            if (i == 0)
            {
                results.Add(new MacroStepData(
                    current.InputKind,
                    current.Key,
                    current.MouseButton,
                    current.MouseX,
                    current.MouseY,
                    holdMs,
                    Math.Clamp(current.StartMs, 0L, MaxGapMs)));
            }
            else
            {
                var prev = rawSteps[i - 1];
                var prevEndMs = prev.EndMs ?? prev.StartMs;
                var gap = current.StartMs - prevEndMs;
                if (gap < 0)
                {
                    results.Add(new MacroStepData(
                        current.InputKind,
                        current.Key,
                        current.MouseButton,
                        current.MouseX,
                        current.MouseY,
                        holdMs,
                        0L,
                        PreserveOverlap: true,
                        OverlapOffsetFromPrevStartMs: Math.Max(0L, current.StartMs - prev.StartMs)));
                }
                else
                {
                    results.Add(new MacroStepData(
                        current.InputKind,
                        current.Key,
                        current.MouseButton,
                        current.MouseX,
                        current.MouseY,
                        holdMs,
                        Math.Clamp(gap, 0L, MaxGapMs)));
                }
            }
        }

        return results;
    }

    public static List<MacroEvent> BuildEventsFromSteps(IReadOnlyList<MacroStepData> steps)
    {
        if (steps is null || steps.Count == 0)
        {
            return new List<MacroEvent>();
        }

        var scheduled = new List<ScheduledEvent>(steps.Count * 2);
        long prevStartMs = 0;
        long prevEndMs = 0;

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            long startMs;
            if (i == 0)
            {
                startMs = Math.Clamp(step.GapBeforeMs, 0L, MaxGapMs);
            }
            else if (step.PreserveOverlap)
            {
                startMs = prevStartMs + Math.Max(0L, step.OverlapOffsetFromPrevStartMs);
            }
            else
            {
                startMs = prevEndMs + Math.Clamp(step.GapBeforeMs, 0L, MaxGapMs);
            }

            var holdMs = Math.Max(1L, step.HoldDurationMs);
            var endMs = startMs + holdMs;

            scheduled.Add(new ScheduledEvent(startMs, MacroKeyAction.Down, i * 2, step));
            scheduled.Add(new ScheduledEvent(endMs, MacroKeyAction.Up, (i * 2) + 1, step));

            prevStartMs = startMs;
            prevEndMs = endMs;
        }

        // At equal timestamps, emit Up before Down so 0 ms sequential gaps release cleanly before re-pressing.
        scheduled.Sort((a, b) =>
        {
            var timeCmp = a.TimeMs.CompareTo(b.TimeMs);
            if (timeCmp != 0)
            {
                return timeCmp;
            }

            var actionCmp = (a.Action == MacroKeyAction.Up ? 0 : 1).CompareTo(b.Action == MacroKeyAction.Up ? 0 : 1);
            return actionCmp != 0 ? actionCmp : a.OrderIndex.CompareTo(b.OrderIndex);
        });

        var result = new List<MacroEvent>(scheduled.Count);
        long lastTimeMs = 0;

        foreach (var item in scheduled)
        {
            var delay = Math.Max(0L, item.TimeMs - lastTimeMs);
            lastTimeMs = item.TimeMs;

            if (item.Step.InputKind == MacroInputKind.Mouse)
            {
                result.Add(MacroEvent.CreateMouse(
                    item.Step.MouseButton ?? MouseButtonKind.Left,
                    item.Action,
                    item.Step.MouseX,
                    item.Step.MouseY,
                    delay));
            }
            else if (item.Step.Key is not null)
            {
                result.Add(new MacroEvent(item.Step.Key, item.Action, delay));
            }
        }

        return result;
    }

    private sealed class RawStep
    {
        public MacroInputKind InputKind { get; init; }
        public KeyBinding? Key { get; init; }
        public MouseButtonKind? MouseButton { get; init; }
        public int MouseX { get; init; }
        public int MouseY { get; init; }
        public long StartMs { get; init; }
        public long? EndMs { get; set; }
    }

    private readonly record struct ScheduledEvent(
        long TimeMs,
        MacroKeyAction Action,
        int OrderIndex,
        MacroStepData Step);
}
