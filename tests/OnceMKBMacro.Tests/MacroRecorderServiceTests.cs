using System.Diagnostics;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class MacroRecorderServiceTests
{
    private static readonly KeyBinding KeyF = new(0x46, 0x21, false, "F");
    private static readonly KeyBinding KeyW = new(0x57, 0x11, false, "W");

    public void RecordPhysicalKey_RecordsPairedDownUpWithDelays()
    {
        var recorder = new MacroRecorderService();
        recorder.StartRecording();
        TestAssert.True(recorder.IsRecording);

        var t0 = Stopwatch.GetTimestamp();
        var t1 = t0 + (long)(0.050 * Stopwatch.Frequency); // +50 ms
        var t2 = t1 + (long)(0.030 * Stopwatch.Frequency); // +30 ms

        recorder.RecordPhysicalKey(KeyF, isKeyDown: true, t0);
        recorder.RecordPhysicalKey(KeyF, isKeyDown: false, t1);
        recorder.RecordPhysicalKey(KeyW, isKeyDown: true, t2);
        recorder.RecordPhysicalKey(KeyW, isKeyDown: false, t2 + (long)(0.020 * Stopwatch.Frequency));

        var events = recorder.StopRecording();
        TestAssert.False(recorder.IsRecording);
        TestAssert.Equal(4, events.Count);

        TestAssert.Equal(MacroKeyAction.Down, events[0].Action);
        TestAssert.Equal(0L, events[0].DelayFromPreviousMs);
        TestAssert.Equal(MacroKeyAction.Up, events[1].Action);
        TestAssert.True(events[1].DelayFromPreviousMs >= 45 && events[1].DelayFromPreviousMs <= 55,
            $"Expected ~50 ms delay, got {events[1].DelayFromPreviousMs}");
        TestAssert.Equal(MacroKeyAction.Down, events[2].Action);
        TestAssert.True(events[2].DelayFromPreviousMs >= 25 && events[2].DelayFromPreviousMs <= 35,
            $"Expected ~30 ms delay, got {events[2].DelayFromPreviousMs}");
        TestAssert.Equal(MacroKeyAction.Up, events[3].Action);
    }

    public void RecordPhysicalKey_SuppressesAutoRepeatDownsAndOrphanUps()
    {
        var recorder = new MacroRecorderService();
        recorder.StartRecording();

        var t0 = Stopwatch.GetTimestamp();

        // Orphan key-up before any key-down must be ignored.
        recorder.RecordPhysicalKey(KeyW, isKeyDown: false, t0);

        // Repeated key-downs while already held must be ignored.
        recorder.RecordPhysicalKey(KeyF, isKeyDown: true, t0);
        recorder.RecordPhysicalKey(KeyF, isKeyDown: true, t0 + 1000);
        recorder.RecordPhysicalKey(KeyF, isKeyDown: true, t0 + 2000);
        recorder.RecordPhysicalKey(KeyF, isKeyDown: false, t0 + (long)(0.020 * Stopwatch.Frequency));

        var events = recorder.StopRecording();
        TestAssert.Equal(2, events.Count);
        TestAssert.Equal(KeyF, events[0].Key);
        TestAssert.Equal(MacroKeyAction.Down, events[0].Action);
        TestAssert.Equal(MacroKeyAction.Up, events[1].Action);
    }

    public void StopRecording_AutoClosesKeysStillHeldDown()
    {
        var recorder = new MacroRecorderService();
        recorder.StartRecording();

        var t0 = Stopwatch.GetTimestamp();
        recorder.RecordPhysicalKey(KeyF, isKeyDown: true, t0);

        var events = recorder.StopRecording();
        TestAssert.Equal(2, events.Count);
        TestAssert.Equal(MacroKeyAction.Down, events[0].Action);
        TestAssert.Equal(MacroKeyAction.Up, events[1].Action);
        TestAssert.Equal(KeyF, events[1].Key);
    }

    public void RecordPhysicalMouse_RecordsPairedDownUpAndAutoClosesHeldButton()
    {
        var recorder = new MacroRecorderService();
        recorder.StartRecording();

        var t0 = Stopwatch.GetTimestamp();
        var t1 = t0 + (long)(0.025 * Stopwatch.Frequency);

        // Orphan up before down must be ignored.
        recorder.RecordPhysicalMouse(MouseButtonKind.Right, isDown: false, 100, 200, t0);

        recorder.RecordPhysicalMouse(MouseButtonKind.Left, isDown: true, 300, 400, t0);
        recorder.RecordPhysicalMouse(MouseButtonKind.Left, isDown: false, 305, 405, t1);
        recorder.RecordPhysicalMouse(MouseButtonKind.Right, isDown: true, 500, 600, t1);

        var events = recorder.StopRecording();
        TestAssert.Equal(4, events.Count);
        TestAssert.Equal(MacroInputKind.Mouse, events[0].InputKind);
        TestAssert.Equal(MouseButtonKind.Left, events[0].MouseButton);
        TestAssert.Equal(300, events[0].MouseX);
        TestAssert.Equal(400, events[0].MouseY);
        TestAssert.Equal(MacroKeyAction.Down, events[0].Action);
        TestAssert.Equal(MacroKeyAction.Up, events[1].Action);

        // Held Right button auto-closed on StopRecording at its last known position.
        TestAssert.Equal(MouseButtonKind.Right, events[2].MouseButton);
        TestAssert.Equal(MacroKeyAction.Down, events[2].Action);
        TestAssert.Equal(MouseButtonKind.Right, events[3].MouseButton);
        TestAssert.Equal(MacroKeyAction.Up, events[3].Action);
        TestAssert.Equal(500, events[3].MouseX);
        TestAssert.Equal(600, events[3].MouseY);
    }

    public void ExactPathMode_ThrottlesMovesAndCapturesScrollsAndDrags()
    {
        var recorder = new MacroRecorderService();
        recorder.StartRecording(new MacroRecordingOptions(
            MouseRecordMode: MouseRecordMode.ExactPath,
            MoveMinDistancePx: 10,
            MoveMinIntervalMs: 25));

        var t0 = Stopwatch.GetTimestamp();
        long Ms(double ms) => t0 + (long)(ms / 1000.0 * Stopwatch.Frequency);

        recorder.RecordPhysicalMouseMove(100, 100, Ms(0));   // accepted (first)
        recorder.RecordPhysicalMouseMove(102, 101, Ms(10));  // ignored (too close & too soon)
        recorder.RecordPhysicalMouseMove(115, 100, Ms(10));  // ignored (too soon, < 3x distance)
        recorder.RecordPhysicalMouseMove(115, 100, Ms(30));  // accepted (>=10px & >=25ms)
        recorder.RecordPhysicalMouseMove(200, 200, Ms(35));  // accepted (large jump >= 3x distance)
        recorder.RecordPhysicalMouse(MouseButtonKind.Left, true, 200, 200, Ms(50));
        recorder.RecordPhysicalMouseMove(300, 250, Ms(90));
        recorder.RecordPhysicalMouse(MouseButtonKind.Left, false, 350, 260, Ms(120));
        recorder.RecordPhysicalMouseWheel(-120, false, 350, 260, Ms(150));
        recorder.RecordPhysicalMouseWheel(120, true, 350, 260, Ms(180));

        var events = recorder.StopRecording();
        TestAssert.Equal(8, events.Count);
        TestAssert.Equal(MacroKeyAction.Move, events[0].Action);
        TestAssert.Equal(MacroKeyAction.Move, events[1].Action);
        TestAssert.Equal(MacroKeyAction.Move, events[2].Action);
        TestAssert.Equal(MacroKeyAction.Down, events[3].Action);
        TestAssert.Equal(MacroKeyAction.Move, events[4].Action);
        TestAssert.Equal(MacroKeyAction.Up, events[5].Action);
        TestAssert.Equal(350, events[5].MouseX);
        TestAssert.Equal(MacroKeyAction.ScrollVertical, events[6].Action);
        TestAssert.Equal(-120, events[6].ScrollDelta);
        TestAssert.Equal(MacroKeyAction.ScrollHorizontal, events[7].Action);
        TestAssert.Equal(120, events[7].ScrollDelta);
    }

    public void ActionsOnlyMode_IgnoresCursorMovesButCapturesScrollAndWindowRelative()
    {
        var recorder = new MacroRecorderService();
        recorder.StartRecording(new MacroRecordingOptions(
            MouseRecordMode: MouseRecordMode.ActionsOnly,
            CoordinateMode: MacroCoordinateMode.WindowRelative,
            CoordinateTransformer: pt => (pt.X - 100, pt.Y - 50, true)));

        var t0 = Stopwatch.GetTimestamp();
        recorder.RecordPhysicalMouseMove(150, 150, t0);
        recorder.RecordPhysicalMouseMove(250, 250, t0 + (long)(0.1 * Stopwatch.Frequency));
        recorder.RecordPhysicalMouse(MouseButtonKind.Left, true, 300, 200, t0 + (long)(0.2 * Stopwatch.Frequency));
        recorder.RecordPhysicalMouse(MouseButtonKind.Left, false, 300, 200, t0 + (long)(0.25 * Stopwatch.Frequency));
        recorder.RecordPhysicalMouseWheel(-240, false, 400, 300, t0 + (long)(0.3 * Stopwatch.Frequency));

        var events = recorder.StopRecording();
        TestAssert.Equal(3, events.Count);
        TestAssert.Equal(200, events[0].MouseX);
        TestAssert.Equal(150, events[0].MouseY);
        TestAssert.True(events[0].IsWindowRelative);
        TestAssert.Equal(300, events[2].MouseX);
        TestAssert.Equal(250, events[2].MouseY);
        TestAssert.True(events[2].IsWindowRelative);
    }

    public void PauseAndResume_ExcludesPausedDurationAndIgnoresInputsWhilePaused()
    {
        var recorder = new MacroRecorderService();
        recorder.StartRecording();

        var t0 = Stopwatch.GetTimestamp();
        recorder.RecordPhysicalKey(KeyF, true, t0);
        recorder.RecordPhysicalKey(KeyF, false, t0 + (long)(0.02 * Stopwatch.Frequency));

        recorder.PauseRecording();
        TestAssert.True(recorder.IsPaused);

        // Ignored while paused.
        recorder.RecordPhysicalKey(KeyW, true, t0 + (long)(0.05 * Stopwatch.Frequency));
        Thread.Sleep(120);

        recorder.ResumeRecording();
        TestAssert.False(recorder.IsPaused);

        var tAfter = Stopwatch.GetTimestamp();
        recorder.RecordPhysicalKey(KeyW, true, tAfter);
        recorder.RecordPhysicalKey(KeyW, false, tAfter + (long)(0.02 * Stopwatch.Frequency));

        var events = recorder.StopRecording();
        TestAssert.Equal(4, events.Count);
        // Paused ~120ms must be excluded, so delay before W should stay small.
        TestAssert.True(events[2].DelayFromPreviousMs < 80,
            $"Expected paused duration to be excluded, got {events[2].DelayFromPreviousMs} ms.");
    }
}
