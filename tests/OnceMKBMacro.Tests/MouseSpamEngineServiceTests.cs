using System.Collections.Concurrent;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class MouseSpamEngineServiceTests
{
    private sealed class FakeMouseInputSender : IInputSenderService
    {
        public ConcurrentQueue<(string Action, MouseButtonKind? Button, int X, int Y)> Events { get; } = new();
        public int ReleaseAllCount { get; private set; }

        public void SendKeyDown(KeyBinding key) { }
        public void SendKeyUp(KeyBinding key) { }
        public void SendMouseDown(MouseButtonKind button) => Events.Enqueue(("Down", button, 0, 0));
        public void SendMouseUp(MouseButtonKind button) => Events.Enqueue(("Up", button, 0, 0));
        public void SendMouseWheel(int delta, bool isHorizontal = false) => Events.Enqueue(("Wheel", null, delta, isHorizontal ? 1 : 0));
        public void MoveCursor(int x, int y) => Events.Enqueue(("Move", null, x, y));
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

    public async Task StartAndStop_SendsPairedMouseClicksAndReleases()
    {
        var sender = new FakeMouseInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var engine = new MouseSpamEngineService(sender, focus);

        var config = new MouseSpamConfig(
            MouseButtonKind.Right,
            MouseClickType.Single,
            false,
            0,
            0,
            25,
            false,
            0,
            false,
            null);

        engine.Start(config);
        TestAssert.True(engine.IsRunning);

        await Task.Delay(140);
        engine.Stop();

        TestAssert.False(engine.IsRunning);
        TestAssert.Equal(0, sender.ReleaseAllCount);

        var events = sender.Events.ToArray();
        TestAssert.True(events.Length >= 2, $"Expected at least one mouse Down/Up pair, got {events.Length}.");
        TestAssert.Contains(events, e => e.Action == "Down" && e.Button == MouseButtonKind.Right);
        TestAssert.Contains(events, e => e.Action == "Up" && e.Button == MouseButtonKind.Right);
    }

    public async Task DoubleClick_SendsTwoClickPairsPerCycle()
    {
        var sender = new FakeMouseInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var engine = new MouseSpamEngineService(sender, focus);

        var config = new MouseSpamConfig(
            MouseButtonKind.Left,
            MouseClickType.Double,
            false,
            0,
            0,
            80,
            false,
            0,
            false,
            null);

        engine.Start(config);
        await Task.Delay(55);
        engine.Stop();

        var downs = sender.Events.Count(e => e.Action == "Down" && e.Button == MouseButtonKind.Left);
        var ups = sender.Events.Count(e => e.Action == "Up" && e.Button == MouseButtonKind.Left);
        TestAssert.True(downs >= 2, $"Expected at least 2 Down events for a double click, got {downs}.");
        TestAssert.True(ups >= 2, $"Expected at least 2 Up events for a double click, got {ups}.");
    }

    public async Task FixedPosition_MovesCursorBeforeClicking()
    {
        var sender = new FakeMouseInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var engine = new MouseSpamEngineService(sender, focus);

        var config = new MouseSpamConfig(
            MouseButtonKind.Left,
            MouseClickType.Single,
            true,
            640,
            480,
            30,
            false,
            0,
            false,
            null);

        engine.Start(config);
        await Task.Delay(90);
        engine.Stop();

        var events = sender.Events.ToArray();
        TestAssert.True(events.Length >= 3);
        TestAssert.Equal(("Move", (MouseButtonKind?)null, 640, 480), events[0]);
        TestAssert.Equal("Down", events[1].Action);
        TestAssert.Equal("Up", events[2].Action);
    }

    public async Task FocusGating_PausesMouseClickingUntilFocused()
    {
        var sender = new FakeMouseInputSender();
        var focus = new FakeWindowFocusService { Focused = false };
        using var engine = new MouseSpamEngineService(sender, focus);

        var targetWindow = new WindowInfo(new IntPtr(1234), "My MMO", "mmo", 999);
        var config = new MouseSpamConfig(
            MouseButtonKind.Left,
            MouseClickType.Single,
            false,
            0,
            0,
            25,
            false,
            0,
            true,
            targetWindow);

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

    public async Task HoldMode_MovesCursorIfFixed_SendsSingleMouseDownAndReleasesOnStop()
    {
        var sender = new FakeMouseInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var engine = new MouseSpamEngineService(sender, focus);

        var config = new MouseSpamConfig(
            MouseButtonKind.Left,
            MouseClickType.Hold,
            true,
            320,
            240,
            25,
            false,
            0,
            false,
            null);

        engine.Start(config);
        await Task.Delay(120);

        var eventsDuringHold = sender.Events.ToArray();
        TestAssert.Equal(1, eventsDuringHold.Count(e => e.Action == "Move" && e.X == 320 && e.Y == 240));
        TestAssert.Equal(1, eventsDuringHold.Count(e => e.Action == "Down" && e.Button == MouseButtonKind.Left));
        TestAssert.Equal(0, eventsDuringHold.Count(e => e.Action == "Up"));
        TestAssert.Equal(1L, engine.ClickCount);

        engine.Stop();
        TestAssert.False(engine.IsRunning);
        TestAssert.Equal(0, sender.ReleaseAllCount);
        TestAssert.Equal(1, sender.Events.Count(e => e.Action == "Up" && e.Button == MouseButtonKind.Left));
    }

    public async Task HoldMode_FocusGating_ReleasesOnFocusLossAndReHoldsOnFocusRegain()
    {
        var sender = new FakeMouseInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var engine = new MouseSpamEngineService(sender, focus);

        var targetWindow = new WindowInfo(new IntPtr(1234), "My MMO", "mmo", 999);
        var config = new MouseSpamConfig(
            MouseButtonKind.Right,
            MouseClickType.Hold,
            false,
            0,
            0,
            25,
            false,
            0,
            true,
            targetWindow);

        engine.Start(config);
        await Task.Delay(90);
        TestAssert.Equal(1, sender.Events.Count(e => e.Action == "Down" && e.Button == MouseButtonKind.Right));
        var upBeforeLoss = sender.Events.Count(e => e.Action == "Up" && e.Button == MouseButtonKind.Right);

        focus.Focused = false;
        await Task.Delay(100);
        TestAssert.True(engine.IsPausedForFocus);
        TestAssert.Equal(0, sender.ReleaseAllCount);
        TestAssert.True(sender.Events.Count(e => e.Action == "Up" && e.Button == MouseButtonKind.Right) > upBeforeLoss, "Expected held mouse button to be released on focus loss.");

        focus.Focused = true;
        await Task.Delay(110);
        engine.Stop();

        TestAssert.False(engine.IsPausedForFocus);
        TestAssert.Equal(2, sender.Events.Count(e => e.Action == "Down" && e.Button == MouseButtonKind.Right));
        TestAssert.Equal(2, sender.Events.Count(e => e.Action == "Up" && e.Button == MouseButtonKind.Right));
    }
}
