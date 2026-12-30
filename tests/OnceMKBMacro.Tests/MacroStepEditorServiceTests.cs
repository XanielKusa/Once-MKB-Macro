using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class MacroStepEditorServiceTests
{
    private static readonly KeyBinding KeyF = new(0x46, 0x21, false, "F");
    private static readonly KeyBinding KeyE = new(0x45, 0x12, false, "E");
    private static readonly KeyBinding KeyCtrl = new(0xA2, 0x1D, false, "Ctrl");
    private static readonly KeyBinding KeyC = new(0x43, 0x2E, false, "C");

    public void ClampGapMs_EnforcesZeroToSixtySecondLimit()
    {
        TestAssert.Equal(0L, MacroStepEditorService.ClampGapMs(-5, -10));
        TestAssert.Equal(0L, MacroStepEditorService.ClampGapMs(0, 0));
        TestAssert.Equal(59_999L, MacroStepEditorService.ClampGapMs(59, 999));
        TestAssert.Equal(60_000L, MacroStepEditorService.ClampGapMs(60, 0));
        TestAssert.Equal(60_000L, MacroStepEditorService.ClampGapMs(60, 500));
        TestAssert.Equal(60_000L, MacroStepEditorService.ClampGapMs(120, 0));

        var (sec, ms) = MacroStepEditorService.SplitGapMs(12_345);
        TestAssert.Equal(12, sec);
        TestAssert.Equal(345, ms);

        var (maxSec, maxMs) = MacroStepEditorService.SplitGapMs(99_999);
        TestAssert.Equal(60, maxSec);
        TestAssert.Equal(0, maxMs);
    }

    public void EditGapAndButtons_RebuildsAccurateEventsAndRoundTrips()
    {
        var original = new List<MacroEvent>
        {
            new(KeyF, MacroKeyAction.Down, 0),
            new(KeyF, MacroKeyAction.Up, 60),
            MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 100, 200, 300),
            MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 100, 200, 45)
        };

        var steps = MacroStepEditorService.ExtractEditableSteps(original);
        TestAssert.Equal(2, steps.Count);

        // Edit Step 1 key F -> E; Edit Step 2 to Right Click with 12s 345ms gap.
        steps[0] = steps[0] with { Key = KeyE };
        steps[1] = steps[1] with
        {
            MouseButton = MouseButtonKind.Right,
            MouseX = 640,
            MouseY = 360,
            GapBeforeMs = MacroStepEditorService.ClampGapMs(12, 345)
        };

        var rebuilt = MacroStepEditorService.BuildEventsFromSteps(steps);
        var formatted = PresetDetailFormatter.BuildMacroSteps(rebuilt);

        TestAssert.Equal(2, formatted.Count);
        TestAssert.Equal("E", formatted[0].InputLabel);
        TestAssert.Equal(60L, formatted[0].HoldDurationMs);
        TestAssert.Equal("Right Click", formatted[1].InputLabel);
        TestAssert.Equal("(640, 360)", formatted[1].PositionText);
        TestAssert.Equal(45L, formatted[1].HoldDurationMs);
        TestAssert.Equal(12_345L, formatted[1].GapBeforeMs);
    }

    public void ZeroMsGap_OrdersPreviousUpBeforeNextDown()
    {
        var steps = new List<MacroStepData>
        {
            new(MacroInputKind.Keyboard, KeyF, null, 0, 0, HoldDurationMs: 50, GapBeforeMs: 0),
            new(MacroInputKind.Keyboard, KeyE, null, 0, 0, HoldDurationMs: 40, GapBeforeMs: 0)
        };

        var events = MacroStepEditorService.BuildEventsFromSteps(steps);
        TestAssert.Equal(4, events.Count);
        TestAssert.Equal(MacroKeyAction.Down, events[0].Action);
        TestAssert.Equal("F", events[0].Key!.DisplayName);
        TestAssert.Equal(MacroKeyAction.Up, events[1].Action);
        TestAssert.Equal("F", events[1].Key!.DisplayName);
        TestAssert.Equal(MacroKeyAction.Down, events[2].Action);
        TestAssert.Equal("E", events[2].Key!.DisplayName);
        TestAssert.Equal(0L, events[2].DelayFromPreviousMs);
        TestAssert.Equal(MacroKeyAction.Up, events[3].Action);
        TestAssert.Equal("E", events[3].Key!.DisplayName);
    }

    public void OverlapPreservation_AndManualGapOverride()
    {
        var chordEvents = new List<MacroEvent>
        {
            new(KeyCtrl, MacroKeyAction.Down, 0),
            new(KeyC, MacroKeyAction.Down, 20),
            new(KeyC, MacroKeyAction.Up, 50),
            new(KeyCtrl, MacroKeyAction.Up, 30)
        };

        var extracted = MacroStepEditorService.ExtractEditableSteps(chordEvents);
        TestAssert.Equal(2, extracted.Count);
        TestAssert.True(extracted[1].PreserveOverlap);
        TestAssert.Equal(20L, extracted[1].OverlapOffsetFromPrevStartMs);

        // Unedited rebuild keeps the overlap.
        var keptOverlap = PresetDetailFormatter.BuildMacroSteps(MacroStepEditorService.BuildEventsFromSteps(extracted));
        TestAssert.True(keptOverlap[1].GapBeforeMs < 0);

        // Overriding with a manual gap converts to clean sequential timing.
        extracted[1] = extracted[1] with { PreserveOverlap = false, GapBeforeMs = 250 };
        var sequential = PresetDetailFormatter.BuildMacroSteps(MacroStepEditorService.BuildEventsFromSteps(extracted));
        TestAssert.Equal(250L, sequential[1].GapBeforeMs);
    }

    public void AdvancedMouseSteps_ExtractAndRebuildDoubleClickDragMovePathAndScroll()
    {
        var events = new List<MacroEvent>
        {
            // Standalone move path (2 points)
            MacroEvent.CreateMouseMove(10, 10, 0),
            MacroEvent.CreateMouseMove(40, 50, 20),
            // Double-click at (100, 100)
            MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 100, 100, 50),
            MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 100, 100, 30),
            MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 101, 101, 70),
            MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 101, 101, 30),
            // Drag from (200, 200) -> (400, 300)
            MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 200, 200, 100),
            MacroEvent.CreateMouseMove(300, 250, 40),
            MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 400, 300, 40),
            // Vertical scroll down
            MacroEvent.CreateMouseScroll(-240, false, 400, 300, 60)
        };

        var steps = MacroStepEditorService.ExtractEditableSteps(events);
        TestAssert.Equal(4, steps.Count);
        TestAssert.Equal(MacroStepKind.MouseMove, steps[0].EffectiveStepKind);
        TestAssert.Equal(2, steps[0].PathWaypoints!.Count);
        TestAssert.Equal(MacroStepKind.MouseDoubleClick, steps[1].EffectiveStepKind);
        TestAssert.Equal(MacroStepKind.MouseDrag, steps[2].EffectiveStepKind);
        TestAssert.Equal(400, steps[2].EndMouseX);
        TestAssert.Equal(300, steps[2].EndMouseY);
        TestAssert.Equal(MacroStepKind.MouseScroll, steps[3].EffectiveStepKind);
        TestAssert.Equal(-240, steps[3].ScrollDelta);

        // Rebuild and verify key actions survive.
        var rebuilt = MacroStepEditorService.BuildEventsFromSteps(steps);
        TestAssert.Equal(2, rebuilt.Count(e => e.Action == MacroKeyAction.Move && e.MouseX <= 40));
        TestAssert.Equal(3, rebuilt.Count(e => e.Action == MacroKeyAction.Down)); // 2 for dblclick + 1 for drag
        TestAssert.Equal(1, rebuilt.Count(e => e.Action == MacroKeyAction.ScrollVertical));

        var formatted = PresetDetailFormatter.BuildMacroSteps(rebuilt);
        TestAssert.Equal("Move Path (2 pts)", formatted[0].InputLabel);
        TestAssert.True(formatted[1].InputLabel.Contains("2×", StringComparison.Ordinal));
        TestAssert.True(formatted[2].InputLabel.Contains("Drag", StringComparison.Ordinal));
        TestAssert.Equal("Scroll Down", formatted[3].InputLabel);
        TestAssert.Equal("2 notches", formatted[3].HoldDurationLabel);
    }
}
