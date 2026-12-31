using System.Collections.Concurrent;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class SpamEngineServiceTests
{
    private sealed class FakeInputSender : IInputSenderService
    {
        public ConcurrentQueue<(string Action, KeyBinding Key)> Events { get; } = new();
        public int ReleaseAllCount { get; private set; }

        public void SendKeyDown(KeyBinding key) => Events.Enqueue(("Down", key));
        public void SendKeyUp(KeyBinding key) => Events.Enqueue(("Up", key));
        public void SendMouseDown(MouseButtonKind button) { }
        public void SendMouseUp(MouseButtonKind button) { }
        public void SendMouseWheel(int delta, bool isHorizontal = false) { }
        public void MoveCursor(int x, int y) { }
        public void ReleaseAllHeldKeys() => ReleaseAllCount++;
    }

    private sealed class FakeWindowFocusService : IWindowFocusService
    {
        public bool Focused { get; set; }

        public IReadOnlyList<WindowInfo> GetOpenWindows() => Array.Empty<WindowInfo>();
        public bool IsTargetWindowFocused(WindowInfo? target) => Focused;
        public WindowBounds? GetWindowBounds(WindowInfo? target) => null;
        public WindowBounds? GetForegroundWindowBounds(out string? processName) { processName = null; return null; }
    }

    private static readonly KeyBinding KeyF = new(0x46, 0x21, false, "F");

    public async Task StartAndStop_SendsPairedKeyEventsAndReleasesHeldKeys()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var engine = new SpamEngineService(sender, focus);

        var config = new SpamConfig(KeyF, 25, false, 0, false, null);
        engine.Start(config);
        TestAssert.True(engine.IsRunning);

        await Task.Delay(140);
        engine.Stop();

        TestAssert.False(engine.IsRunning);
        TestAssert.Equal(0, sender.ReleaseAllCount);

        var events = sender.Events.ToArray();
        TestAssert.True(events.Length >= 2, $"Expected at least one Down/Up pair, got {events.Length}.");
        TestAssert.Contains(events, e => e.Action == "Down" && e.Key == KeyF);
        TestAssert.Contains(events, e => e.Action == "Up" && e.Key == KeyF);
    }

    public async Task FocusGating_PausesSendingWhenTargetWindowNotFocusedAndResumesWhenFocused()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = false };
        using var engine = new SpamEngineService(sender, focus);

        var targetWindow = new WindowInfo(new IntPtr(1234), "My MMO", "mmo", 999);
        var config = new SpamConfig(KeyF, 25, false, 0, true, targetWindow);

        engine.Start(config);
        await Task.Delay(100);

        TestAssert.True(engine.IsPausedForFocus);
        TestAssert.Empty(sender.Events);

        focus.Focused = true;
        await Task.Delay(120);
        engine.Stop();

        TestAssert.False(engine.IsPausedForFocus);
        TestAssert.NotEmpty(sender.Events);
    }

    public async Task HoldMode_SendsSingleKeyDownAndReleasesOnStop()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var engine = new SpamEngineService(sender, focus);

        var config = new SpamConfig(KeyF, 25, false, 0, false, null, HoldKey: true);
        engine.Start(config);
        await Task.Delay(120);

        var eventsDuringHold = sender.Events.ToArray();
        TestAssert.Equal(1, eventsDuringHold.Count(e => e.Action == "Down" && e.Key == KeyF));
        TestAssert.Equal(0, eventsDuringHold.Count(e => e.Action == "Up"));
        TestAssert.Equal(1L, engine.PressCount);

        engine.Stop();
        TestAssert.False(engine.IsRunning);
        TestAssert.Equal(0, sender.ReleaseAllCount);
        TestAssert.Equal(1, sender.Events.Count(e => e.Action == "Up" && e.Key == KeyF));
    }

    public async Task HoldMode_FocusGating_ReleasesOnFocusLossAndReHoldsOnFocusRegain()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var engine = new SpamEngineService(sender, focus);

        var targetWindow = new WindowInfo(new IntPtr(1234), "My MMO", "mmo", 999);
        var config = new SpamConfig(KeyF, 25, false, 0, true, targetWindow, HoldKey: true);

        engine.Start(config);
        await Task.Delay(90);
        TestAssert.Equal(1, sender.Events.Count(e => e.Action == "Down" && e.Key == KeyF));
        var upBeforeLoss = sender.Events.Count(e => e.Action == "Up" && e.Key == KeyF);

        focus.Focused = false;
        await Task.Delay(100);
        TestAssert.True(engine.IsPausedForFocus);
        TestAssert.Equal(0, sender.ReleaseAllCount);
        TestAssert.True(sender.Events.Count(e => e.Action == "Up" && e.Key == KeyF) > upBeforeLoss, "Expected held key to be released on focus loss.");

        focus.Focused = true;
        await Task.Delay(110);
        engine.Stop();

        TestAssert.False(engine.IsPausedForFocus);
        TestAssert.Equal(2, sender.Events.Count(e => e.Action == "Down" && e.Key == KeyF));
        TestAssert.Equal(2, sender.Events.Count(e => e.Action == "Up" && e.Key == KeyF));
    }
}
