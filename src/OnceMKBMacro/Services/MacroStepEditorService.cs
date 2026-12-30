using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

public enum MacroStepKind
{
    KeyPress,
    MouseClick,
    MouseDoubleClick,
    MouseDrag,
    MouseScroll,
    MouseMove
}

public sealed record MacroMoveWaypoint(int X, int Y, long DelayMs);

/// <summary>
/// Editable representation of a single macro step (key press, mouse click, double-click, drag, scroll, or move path).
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
    long OverlapOffsetFromPrevStartMs = 0,
    MacroStepKind? ExplicitStepKind = null,
    int? EndMouseX = null,
    int? EndMouseY = null,
    int ScrollDelta = 0,
    bool IsHorizontalScroll = false,
    bool IsWindowRelative = false,
    long DoubleClickInnerGapMs = 60,
    IReadOnlyList<MacroMoveWaypoint>? PathWaypoints = null)
{
    public MacroStepKind EffectiveStepKind => ExplicitStepKind
        ?? (InputKind == MacroInputKind.Keyboard ? MacroStepKind.KeyPress : MacroStepKind.MouseClick);
}

/// <summary>
/// Pure service for decomposing recorded macro events into editable steps (including clicks,
/// double-clicks, drags, scrolls, and cursor paths), enforcing the 0–60 second gap limit,
/// and rebuilding ordered MacroEvent sequences.
/// </summary>
public static class MacroStepEditorService
{
    public const int MaxGapSeconds = 60;
    public const long MaxGapMs = 60_000L;
    public const int DefaultWheelNotchDelta = 120;
    public const int DragDistanceThresholdPx = 5;
    public const long DoubleClickMaxGapMs = 350L;
    public const int DoubleClickMaxDistancePx = 6;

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
        var openMouseSteps = new List<RawStep>();
        var pendingMoves = new List<(int X, int Y, long TimeMs, bool IsRelative)>();
        long timelineMs = 0;

        void FlushPendingMoves()
        {
            if (pendingMoves.Count == 0)
            {
                return;
            }

            var first = pendingMoves[0];
            var last = pendingMoves[^1];
            var waypoints = new List<MacroMoveWaypoint>(pendingMoves.Count);
            for (var i = 0; i < pendingMoves.Count; i++)
            {
                var delay = i == 0 ? 0L : Math.Max(0L, pendingMoves[i].TimeMs - pendingMoves[i - 1].TimeMs);
                waypoints.Add(new MacroMoveWaypoint(pendingMoves[i].X, pendingMoves[i].Y, delay));
            }

            rawSteps.Add(new RawStep
            {
                InputKind = MacroInputKind.Mouse,
                StepKind = MacroStepKind.MouseMove,
                MouseX = last.X,
                MouseY = last.Y,
                IsWindowRelative = last.IsRelative,
                StartMs = first.TimeMs,
                EndMs = last.TimeMs,
                PathWaypoints = waypoints
            });

            pendingMoves.Clear();
        }

        foreach (var ev in events)
        {
            timelineMs += Math.Max(0, ev.DelayFromPreviousMs);

            if (ev.InputKind == MacroInputKind.Mouse && ev.Action == MacroKeyAction.Move)
            {
                if (openMouseSteps.Count > 0)
                {
                    foreach (var open in openMouseSteps)
                    {
                        open.DragMoves.Add((ev.MouseX, ev.MouseY, timelineMs, ev.IsWindowRelative));
                    }
                }
                else
                {
                    pendingMoves.Add((ev.MouseX, ev.MouseY, timelineMs, ev.IsWindowRelative));
                }

                continue;
            }

            if (ev.InputKind == MacroInputKind.Mouse &&
                ev.Action is MacroKeyAction.ScrollVertical or MacroKeyAction.ScrollHorizontal)
            {
                FlushPendingMoves();
                rawSteps.Add(new RawStep
                {
                    InputKind = MacroInputKind.Mouse,
                    StepKind = MacroStepKind.MouseScroll,
                    MouseX = ev.MouseX,
                    MouseY = ev.MouseY,
                    ScrollDelta = ev.ScrollDelta,
                    IsHorizontalScroll = ev.Action == MacroKeyAction.ScrollHorizontal,
                    IsWindowRelative = ev.IsWindowRelative,
                    StartMs = timelineMs,
                    EndMs = timelineMs
                });
                continue;
            }

            if (ev.Action == MacroKeyAction.Down)
            {
                FlushPendingMoves();
                var step = new RawStep
                {
                    InputKind = ev.InputKind,
                    StepKind = ev.InputKind == MacroInputKind.Mouse ? MacroStepKind.MouseClick : MacroStepKind.KeyPress,
                    Key = ev.Key,
                    MouseButton = ev.MouseButton,
                    MouseX = ev.MouseX,
                    MouseY = ev.MouseY,
                    IsWindowRelative = ev.IsWindowRelative,
                    StartMs = timelineMs,
                    EndMs = null
                };
                rawSteps.Add(step);
                if (ev.InputKind == MacroInputKind.Mouse)
                {
                    openMouseSteps.Add(step);
                }
            }
            else if (ev.Action == MacroKeyAction.Up)
            {
                RawStep? matched = null;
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
                        matched = candidate;
                        break;
                    }
                }

                if (matched is not null)
                {
                    matched.EndMs = timelineMs;
                    if (matched.InputKind == MacroInputKind.Mouse)
                    {
                        openMouseSteps.Remove(matched);
                        var movedDist = Math.Abs(ev.MouseX - matched.MouseX) >= DragDistanceThresholdPx ||
                                        Math.Abs(ev.MouseY - matched.MouseY) >= DragDistanceThresholdPx;
                        if (movedDist || matched.DragMoves.Count > 0)
                        {
                            matched.StepKind = MacroStepKind.MouseDrag;
                            matched.EndMouseX = ev.MouseX;
                            matched.EndMouseY = ev.MouseY;

                            if (matched.DragMoves.Count > 0)
                            {
                                var dragWaypoints = new List<MacroMoveWaypoint>(matched.DragMoves.Count);
                                long prevMoveTime = matched.StartMs;
                                foreach (var mv in matched.DragMoves)
                                {
                                    dragWaypoints.Add(new MacroMoveWaypoint(mv.X, mv.Y, Math.Max(0L, mv.TimeMs - prevMoveTime)));
                                    prevMoveTime = mv.TimeMs;
                                }
                                matched.PathWaypoints = dragWaypoints;
                            }
                        }
                    }
                }
            }
        }

        FlushPendingMoves();

        var finalTimelineMs = timelineMs;
        var results = new List<MacroStepData>(rawSteps.Count);

        for (var i = 0; i < rawSteps.Count; i++)
        {
            var current = rawSteps[i];
            var effectiveEndMs = current.EndMs ?? finalTimelineMs;
            var rawHoldMs = Math.Max(0L, effectiveEndMs - current.StartMs);
            var holdMs = current.StepKind is MacroStepKind.MouseScroll or MacroStepKind.MouseMove
                ? rawHoldMs
                : Math.Max(1L, rawHoldMs);

            if (i == 0)
            {
                results.Add(new MacroStepData(
                    InputKind: current.InputKind,
                    Key: current.Key,
                    MouseButton: current.MouseButton,
                    MouseX: current.MouseX,
                    MouseY: current.MouseY,
                    HoldDurationMs: holdMs,
                    GapBeforeMs: Math.Clamp(current.StartMs, 0L, MaxGapMs),
                    ExplicitStepKind: current.StepKind,
                    EndMouseX: current.EndMouseX,
                    EndMouseY: current.EndMouseY,
                    ScrollDelta: current.ScrollDelta,
                    IsHorizontalScroll: current.IsHorizontalScroll,
                    IsWindowRelative: current.IsWindowRelative,
                    PathWaypoints: current.PathWaypoints));
            }
            else
            {
                var prev = rawSteps[i - 1];
                var prevEndMs = prev.EndMs ?? prev.StartMs;
                var gap = current.StartMs - prevEndMs;
                if (gap < 0)
                {
                    results.Add(new MacroStepData(
                        InputKind: current.InputKind,
                        Key: current.Key,
                        MouseButton: current.MouseButton,
                        MouseX: current.MouseX,
                        MouseY: current.MouseY,
                        HoldDurationMs: holdMs,
                        GapBeforeMs: 0L,
                        PreserveOverlap: true,
                        OverlapOffsetFromPrevStartMs: Math.Max(0L, current.StartMs - prev.StartMs),
                        ExplicitStepKind: current.StepKind,
                        EndMouseX: current.EndMouseX,
                        EndMouseY: current.EndMouseY,
                        ScrollDelta: current.ScrollDelta,
                        IsHorizontalScroll: current.IsHorizontalScroll,
                        IsWindowRelative: current.IsWindowRelative,
                        PathWaypoints: current.PathWaypoints));
                }
                else
                {
                    results.Add(new MacroStepData(
                        InputKind: current.InputKind,
                        Key: current.Key,
                        MouseButton: current.MouseButton,
                        MouseX: current.MouseX,
                        MouseY: current.MouseY,
                        HoldDurationMs: holdMs,
                        GapBeforeMs: Math.Clamp(gap, 0L, MaxGapMs),
                        ExplicitStepKind: current.StepKind,
                        EndMouseX: current.EndMouseX,
                        EndMouseY: current.EndMouseY,
                        ScrollDelta: current.ScrollDelta,
                        IsHorizontalScroll: current.IsHorizontalScroll,
                        IsWindowRelative: current.IsWindowRelative,
                        PathWaypoints: current.PathWaypoints));
                }
            }
        }

        // Post-pass: coalesce consecutive fast identical clicks at the same spot into MouseDoubleClick.
        var coalesced = new List<MacroStepData>(results.Count);
        for (var i = 0; i < results.Count; i++)
        {
            var cur = results[i];
            if (i + 1 < results.Count)
            {
                var next = results[i + 1];
                if (cur.EffectiveStepKind == MacroStepKind.MouseClick &&
                    next.EffectiveStepKind == MacroStepKind.MouseClick &&
                    cur.MouseButton == next.MouseButton &&
                    cur.IsWindowRelative == next.IsWindowRelative &&
                    !next.PreserveOverlap &&
                    next.GapBeforeMs <= DoubleClickMaxGapMs &&
                    Math.Abs(next.MouseX - cur.MouseX) <= DoubleClickMaxDistancePx &&
                    Math.Abs(next.MouseY - cur.MouseY) <= DoubleClickMaxDistancePx)
                {
                    coalesced.Add(cur with
                    {
                        ExplicitStepKind = MacroStepKind.MouseDoubleClick,
                        DoubleClickInnerGapMs = Math.Max(1L, next.GapBeforeMs)
                    });
                    i++;
                    continue;
                }
            }

            coalesced.Add(cur);
        }

        return coalesced;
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
        var orderCounter = 0;

        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            var kind = step.EffectiveStepKind;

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

            long endMs;

            switch (kind)
            {
                case MacroStepKind.KeyPress when step.Key is not null:
                {
                    var holdMs = Math.Max(1L, step.HoldDurationMs);
                    endMs = startMs + holdMs;
                    scheduled.Add(new ScheduledEvent(startMs, MacroKeyAction.Down, orderCounter++, MacroInputKind.Keyboard, step.Key, null, 0, 0, 0, false));
                    scheduled.Add(new ScheduledEvent(endMs, MacroKeyAction.Up, orderCounter++, MacroInputKind.Keyboard, step.Key, null, 0, 0, 0, false));
                    break;
                }

                case MacroStepKind.MouseClick:
                {
                    var button = step.MouseButton ?? MouseButtonKind.Left;
                    var holdMs = Math.Max(1L, step.HoldDurationMs);
                    endMs = startMs + holdMs;
                    scheduled.Add(new ScheduledEvent(startMs, MacroKeyAction.Down, orderCounter++, MacroInputKind.Mouse, null, button, step.MouseX, step.MouseY, 0, step.IsWindowRelative));
                    scheduled.Add(new ScheduledEvent(endMs, MacroKeyAction.Up, orderCounter++, MacroInputKind.Mouse, null, button, step.MouseX, step.MouseY, 0, step.IsWindowRelative));
                    break;
                }

                case MacroStepKind.MouseDoubleClick:
                {
                    var button = step.MouseButton ?? MouseButtonKind.Left;
                    var holdMs = Math.Max(1L, step.HoldDurationMs);
                    var innerGapMs = Math.Max(1L, step.DoubleClickInnerGapMs);
                    var up1 = startMs + holdMs;
                    var down2 = up1 + innerGapMs;
                    endMs = down2 + holdMs;
                    scheduled.Add(new ScheduledEvent(startMs, MacroKeyAction.Down, orderCounter++, MacroInputKind.Mouse, null, button, step.MouseX, step.MouseY, 0, step.IsWindowRelative));
                    scheduled.Add(new ScheduledEvent(up1, MacroKeyAction.Up, orderCounter++, MacroInputKind.Mouse, null, button, step.MouseX, step.MouseY, 0, step.IsWindowRelative));
                    scheduled.Add(new ScheduledEvent(down2, MacroKeyAction.Down, orderCounter++, MacroInputKind.Mouse, null, button, step.MouseX, step.MouseY, 0, step.IsWindowRelative));
                    scheduled.Add(new ScheduledEvent(endMs, MacroKeyAction.Up, orderCounter++, MacroInputKind.Mouse, null, button, step.MouseX, step.MouseY, 0, step.IsWindowRelative));
                    break;
                }

                case MacroStepKind.MouseDrag:
                {
                    var button = step.MouseButton ?? MouseButtonKind.Left;
                    var endX = step.EndMouseX ?? step.MouseX;
                    var endY = step.EndMouseY ?? step.MouseY;
                    var holdMs = Math.Max(1L, step.HoldDurationMs);
                    scheduled.Add(new ScheduledEvent(startMs, MacroKeyAction.Down, orderCounter++, MacroInputKind.Mouse, null, button, step.MouseX, step.MouseY, 0, step.IsWindowRelative));

                    long lastMoveTime = startMs;
                    if (step.PathWaypoints is { Count: > 0 })
                    {
                        foreach (var wp in step.PathWaypoints)
                        {
                            lastMoveTime += Math.Max(0L, wp.DelayMs);
                            scheduled.Add(new ScheduledEvent(lastMoveTime, MacroKeyAction.Move, orderCounter++, MacroInputKind.Mouse, null, null, wp.X, wp.Y, 0, step.IsWindowRelative));
                        }
                    }

                    endMs = Math.Max(startMs + holdMs, lastMoveTime);
                    scheduled.Add(new ScheduledEvent(endMs, MacroKeyAction.Up, orderCounter++, MacroInputKind.Mouse, null, button, endX, endY, 0, step.IsWindowRelative));
                    break;
                }

                case MacroStepKind.MouseScroll:
                {
                    var delta = step.ScrollDelta != 0 ? step.ScrollDelta : -DefaultWheelNotchDelta;
                    var action = step.IsHorizontalScroll ? MacroKeyAction.ScrollHorizontal : MacroKeyAction.ScrollVertical;
                    endMs = startMs;
                    scheduled.Add(new ScheduledEvent(startMs, action, orderCounter++, MacroInputKind.Mouse, null, null, step.MouseX, step.MouseY, delta, step.IsWindowRelative));
                    break;
                }

                case MacroStepKind.MouseMove:
                {
                    if (step.PathWaypoints is { Count: > 1 })
                    {
                        var originalEnd = step.PathWaypoints[^1];
                        var shiftX = step.MouseX - originalEnd.X;
                        var shiftY = step.MouseY - originalEnd.Y;
                        long cursorMs = startMs;

                        for (var w = 0; w < step.PathWaypoints.Count; w++)
                        {
                            var wp = step.PathWaypoints[w];
                            cursorMs += w == 0 ? 0L : Math.Max(0L, wp.DelayMs);
                            var wx = wp.X + shiftX;
                            var wy = wp.Y + shiftY;
                            scheduled.Add(new ScheduledEvent(cursorMs, MacroKeyAction.Move, orderCounter++, MacroInputKind.Mouse, null, null, wx, wy, 0, step.IsWindowRelative));
                        }

                        endMs = cursorMs;
                    }
                    else
                    {
                        endMs = startMs;
                        scheduled.Add(new ScheduledEvent(startMs, MacroKeyAction.Move, orderCounter++, MacroInputKind.Mouse, null, null, step.MouseX, step.MouseY, 0, step.IsWindowRelative));
                    }
                    break;
                }

                default:
                    endMs = startMs;
                    break;
            }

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

            var rankA = a.Action == MacroKeyAction.Up ? 0 : (a.Action == MacroKeyAction.Move ? 1 : 2);
            var rankB = b.Action == MacroKeyAction.Up ? 0 : (b.Action == MacroKeyAction.Move ? 1 : 2);
            var actionCmp = rankA.CompareTo(rankB);
            return actionCmp != 0 ? actionCmp : a.OrderIndex.CompareTo(b.OrderIndex);
        });

        var result = new List<MacroEvent>(scheduled.Count);
        long lastTimeMs = 0;

        foreach (var item in scheduled)
        {
            var delay = Math.Max(0L, item.TimeMs - lastTimeMs);
            lastTimeMs = item.TimeMs;

            if (item.InputKind == MacroInputKind.Mouse)
            {
                result.Add(item.Action switch
                {
                    MacroKeyAction.Move => MacroEvent.CreateMouseMove(item.X, item.Y, delay, item.IsWindowRelative),
                    MacroKeyAction.ScrollVertical => MacroEvent.CreateMouseScroll(item.ScrollDelta, false, item.X, item.Y, delay, item.IsWindowRelative),
                    MacroKeyAction.ScrollHorizontal => MacroEvent.CreateMouseScroll(item.ScrollDelta, true, item.X, item.Y, delay, item.IsWindowRelative),
                    _ => MacroEvent.CreateMouse(item.MouseButton ?? MouseButtonKind.Left, item.Action, item.X, item.Y, delay, item.IsWindowRelative)
                });
            }
            else if (item.Key is not null)
            {
                result.Add(new MacroEvent(item.Key, item.Action, delay));
            }
        }

        return result;
    }

    private sealed class RawStep
    {
        public MacroInputKind InputKind { get; init; }
        public MacroStepKind StepKind { get; set; }
        public KeyBinding? Key { get; init; }
        public MouseButtonKind? MouseButton { get; init; }
        public int MouseX { get; init; }
        public int MouseY { get; init; }
        public int? EndMouseX { get; set; }
        public int? EndMouseY { get; set; }
        public int ScrollDelta { get; init; }
        public bool IsHorizontalScroll { get; init; }
        public bool IsWindowRelative { get; init; }
        public long StartMs { get; init; }
        public long? EndMs { get; set; }
        public List<(int X, int Y, long TimeMs, bool IsRelative)> DragMoves { get; } = new();
        public IReadOnlyList<MacroMoveWaypoint>? PathWaypoints { get; set; }
    }

    private readonly record struct ScheduledEvent(
        long TimeMs,
        MacroKeyAction Action,
        int OrderIndex,
        MacroInputKind InputKind,
        KeyBinding? Key,
        MouseButtonKind? MouseButton,
        int X,
        int Y,
        int ScrollDelta,
        bool IsWindowRelative);
}
