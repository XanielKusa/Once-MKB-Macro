using System.Diagnostics;
using GeminiKBMacro.Models;
using GeminiKBMacro.Services;

namespace GeminiKBMacro.Tests;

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

        // Held Right button auto-closed on StopRecording.
        TestAssert.Equal(MouseButtonKind.Right, events[2].MouseButton);
        TestAssert.Equal(MacroKeyAction.Down, events[2].Action);
        TestAssert.Equal(MouseButtonKind.Right, events[3].MouseButton);
        TestAssert.Equal(MacroKeyAction.Up, events[3].Action);
    }
}
