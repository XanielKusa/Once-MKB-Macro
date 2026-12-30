using System.Collections.Concurrent;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class MacroPlaybackServiceTests
{
    private sealed class FakeInputSender : IInputSenderService
    {
        public ConcurrentQueue<string> Events { get; } = new();
        public int ReleaseAllCount { get; private set; }

        public void SendKeyDown(KeyBinding key) => Events.Enqueue($"KeyDown:{key.DisplayName}");
        public void SendKeyUp(KeyBinding key) => Events.Enqueue($"KeyUp:{key.DisplayName}");
        public void SendMouseDown(MouseButtonKind button) => Events.Enqueue($"MouseDown:{button}");
        public void SendMouseUp(MouseButtonKind button) => Events.Enqueue($"MouseUp:{button}");
        public void SendMouseWheel(int delta, bool isHorizontal = false) => Events.Enqueue($"Wheel:{(isHorizontal ? "H" : "V")}:{delta}");
        public void MoveCursor(int x, int y) => Events.Enqueue($"Move:{x},{y}");
        public void ReleaseAllHeldKeys() => ReleaseAllCount++;
    }

    private sealed class FakeWindowFocusService : IWindowFocusService
    {
        public bool Focused { get; set; }
        public WindowBounds? Bounds { get; set; }

        public IReadOnlyList<WindowInfo> GetOpenWindows() => Array.Empty<WindowInfo>();
        public bool IsTargetWindowFocused(WindowInfo? target) => Focused;
        public WindowBounds? GetWindowBounds(WindowInfo? target) => Bounds;
        public WindowBounds? GetForegroundWindowBounds(out string? processName) { processName = null; return Bounds; }
    }

    private static readonly KeyBinding KeyF = new(0x46, 0x21, false, "F");
    private static readonly KeyBinding KeyG = new(0x47, 0x22, false, "G");

    private static MacroDefinition BuildTwoKeyMacro() => new()
    {
        Name = "Collect + Interact",
        Events = new List<MacroEvent>
        {
            new(KeyF, MacroKeyAction.Down, 0),
            new(KeyF, MacroKeyAction.Up, 10),
            new(KeyG, MacroKeyAction.Down, 10),
            new(KeyG, MacroKeyAction.Up, 10)
        }
    };

    public async Task PlaybackOnce_PlaysSequenceOnceAndReleasesKeys()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var playback = new MacroPlaybackService(sender, focus);

        var config = new MacroPlaybackConfig(BuildTwoKeyMacro(), MacroPlaybackMode.Once, 1, false, null);
        playback.Start(config);

        await WaitUntilAsync(() => !playback.IsPlaying, timeoutMs: 1500);

        TestAssert.False(playback.IsPlaying);
        var events = sender.Events.ToArray();
        TestAssert.Equal(4, events.Length);
        TestAssert.Equal("KeyDown:F", events[0]);
        TestAssert.Equal("KeyUp:F", events[1]);
        TestAssert.Equal("KeyDown:G", events[2]);
        TestAssert.Equal("KeyUp:G", events[3]);
        TestAssert.True(sender.ReleaseAllCount >= 1);
    }

    public async Task PlaybackRepeatCount_PlaysExactNumberOfIterations()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var playback = new MacroPlaybackService(sender, focus);

        var config = new MacroPlaybackConfig(BuildTwoKeyMacro(), MacroPlaybackMode.RepeatCount, 3, false, null);
        playback.Start(config);

        await WaitUntilAsync(() => !playback.IsPlaying, timeoutMs: 2500);

        TestAssert.False(playback.IsPlaying);
        TestAssert.Equal(12, sender.Events.Count);
    }

    public async Task PlaybackLoop_RepeatsUntilStoppedAndReleasesKeys()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var playback = new MacroPlaybackService(sender, focus);

        var config = new MacroPlaybackConfig(BuildTwoKeyMacro(), MacroPlaybackMode.LoopUntilStopped, 1, false, null);
        playback.Start(config);

        await Task.Delay(180);
        TestAssert.True(playback.IsPlaying);
        playback.Stop();

        TestAssert.False(playback.IsPlaying);
        TestAssert.True(sender.Events.Count >= 8, $"Expected multiple loop passes, got {sender.Events.Count} events.");
        TestAssert.True(sender.ReleaseAllCount >= 1);
    }

    public async Task PlaybackFocusGating_PausesUntilTargetWindowFocused()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = false };
        using var playback = new MacroPlaybackService(sender, focus);

        var targetWindow = new WindowInfo(new IntPtr(1234), "My MMO", "mmo", 999);
        var config = new MacroPlaybackConfig(BuildTwoKeyMacro(), MacroPlaybackMode.Once, 1, true, targetWindow);

        playback.Start(config);
        await Task.Delay(100);

        TestAssert.True(playback.IsPausedForFocus);
        TestAssert.Empty(sender.Events);

        focus.Focused = true;
        await WaitUntilAsync(() => !playback.IsPlaying, timeoutMs: 1500);

        TestAssert.False(playback.IsPausedForFocus);
        TestAssert.Equal(4, sender.Events.Count);
    }

    public async Task PlaybackMouseEvents_ReplaysClicksAndOptionalPositions()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var playback = new MacroPlaybackService(sender, focus);

        var macro = new MacroDefinition
        {
            Name = "Click + Key",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 500, 300, 0),
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 500, 300, 10),
                new(KeyF, MacroKeyAction.Down, 10),
                new(KeyF, MacroKeyAction.Up, 10)
            }
        };

        var config = new MacroPlaybackConfig(macro, MacroPlaybackMode.Once, 1, false, null, ReplayMousePositions: true);
        playback.Start(config);

        await WaitUntilAsync(() => !playback.IsPlaying, timeoutMs: 1500);

        var events = sender.Events.ToArray();
        TestAssert.Equal(6, events.Length);
        TestAssert.Equal("Move:500,300", events[0]);
        TestAssert.Equal("MouseDown:Left", events[1]);
        TestAssert.Equal("Move:500,300", events[2]);
        TestAssert.Equal("MouseUp:Left", events[3]);
        TestAssert.Equal("KeyDown:F", events[4]);
        TestAssert.Equal("KeyUp:F", events[5]);
    }

    public async Task PlaybackMoveDragScrollAndWindowRelative_DispatchesAccurately()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true, Bounds = new WindowBounds(200, 100, 1280, 720) };
        using var playback = new MacroPlaybackService(sender, focus);

        var macro = new MacroDefinition
        {
            Name = "Path + Drag + Scroll",
            CoordinateMode = MacroCoordinateMode.WindowRelative,
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouseMove(10, 20, 0, isWindowRelative: true),
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 10, 20, 5, isWindowRelative: true),
                MacroEvent.CreateMouseMove(50, 60, 5, isWindowRelative: true),
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 100, 80, 5, isWindowRelative: true),
                MacroEvent.CreateMouseScroll(-120, isHorizontal: false, 100, 80, 5, isWindowRelative: true),
                MacroEvent.CreateMouseScroll(120, isHorizontal: true, 100, 80, 5, isWindowRelative: true)
            }
        };

        playback.Start(new MacroPlaybackConfig(macro, MacroPlaybackMode.Once, 1, false, null, ReplayMousePositions: false));
        await WaitUntilAsync(() => !playback.IsPlaying, timeoutMs: 1500);

        var events = sender.Events.ToArray();
        TestAssert.True(events.Contains("Move:210,120"), "Expected offset start move.");
        TestAssert.True(events.Contains("MouseDown:Left"), "Expected drag mouse down.");
        TestAssert.True(events.Contains("Move:250,160"), "Expected intermediate drag move.");
        TestAssert.True(events.Contains("Move:300,180"), "Expected offset drag end move.");
        TestAssert.True(events.Contains("MouseUp:Left"), "Expected drag mouse up.");
        TestAssert.True(events.Contains("Wheel:V:-120"), "Expected vertical scroll.");
        TestAssert.True(events.Contains("Wheel:H:120"), "Expected horizontal scroll.");
    }

    public async Task PlaybackSpeed_ScalesMacroDuration()
    {
        var sender = new FakeInputSender();
        var focus = new FakeWindowFocusService { Focused = true };
        using var playback = new MacroPlaybackService(sender, focus);

        var macro = new MacroDefinition
        {
            Name = "Timed",
            Events = new List<MacroEvent>
            {
                new(KeyF, MacroKeyAction.Down, 0),
                new(KeyF, MacroKeyAction.Up, 160)
            }
        };

        var sw = System.Diagnostics.Stopwatch.StartNew();
        playback.Start(new MacroPlaybackConfig(macro, MacroPlaybackMode.Once, 1, false, null, PlaybackSpeed: 2.0));
        await WaitUntilAsync(() => !playback.IsPlaying, timeoutMs: 1500);
        sw.Stop();

        TestAssert.True(sw.ElapsedMilliseconds >= 60 && sw.ElapsedMilliseconds < 145,
            $"Expected 2x speed (~80ms), got {sw.ElapsedMilliseconds}ms.");
    }

    public void VirtualDesktopAbsolute_HandlesNegativeMultiMonitorOrigin()
    {
        var (dx0, dy0) = InputSenderService.ToVirtualDesktopAbsolute(-1920, 0, -1920, 0, 3840, 1080);
        TestAssert.Equal(0, dx0);
        TestAssert.Equal(0, dy0);

        var (dxMax, dyMax) = InputSenderService.ToVirtualDesktopAbsolute(1919, 1079, -1920, 0, 3840, 1080);
        TestAssert.Equal(65535, dxMax);
        TestAssert.Equal(65535, dyMax);
    }

    private static async Task WaitUntilAsync(Func<bool> predicate, int timeoutMs)
    {
        var start = Environment.TickCount64;
        while (!predicate() && (Environment.TickCount64 - start) < timeoutMs)
        {
            await Task.Delay(15);
        }
    }
}
