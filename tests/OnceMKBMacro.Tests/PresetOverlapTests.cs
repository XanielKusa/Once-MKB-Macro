using System.Collections.Concurrent;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class PresetOverlapTests
{
    private sealed class RecordingInputSender : IInputSenderService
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

    private sealed class AlwaysFocusedWindowService : IWindowFocusService
    {
        public IReadOnlyList<WindowInfo> GetOpenWindows() => Array.Empty<WindowInfo>();
        public bool IsTargetWindowFocused(WindowInfo? target) => true;
        public WindowBounds? GetWindowBounds(WindowInfo? target) => null;
        public WindowBounds? GetForegroundWindowBounds(out string? processName) { processName = null; return null; }
    }

    private static readonly KeyBinding KeySpace = new(0x20, 0x39, false, "Space");
    private static readonly KeyBinding KeyF = new(0x46, 0x21, false, "F");

    public void NonOverlappingTwoMouseAndOneKeyboard_ReturnsNoConflict()
    {
        var lmb = FavouritePresetHelper.CreateMousePresetFavourite(
            "OH - LMB", MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 0, 0, 50, true, 10, false, null);
        var rmb = FavouritePresetHelper.CreateMousePresetFavourite(
            "OH - Hold RMB", MouseButtonKind.Right, MouseClickType.Hold, false, 0, 0, 0, 0, 100, false, 0, false, null);
        var jump = FavouritePresetHelper.CreateSpamPresetFavourite(
            "OH - Jump", KeySpace, 0, 0, 100, true, 15, false, null);

        var macros = Array.Empty<MacroDefinition>();

        TestAssert.Null(PresetOverlapDetector.FindConflict(new[] { lmb }, rmb, macros, "test"));
        TestAssert.Null(PresetOverlapDetector.FindConflict(new[] { lmb, rmb }, jump, macros, "test"));
    }

    public void OverlappingMousePresets_DetectsLeftClickConflict()
    {
        var lmbSpam = FavouritePresetHelper.CreateMousePresetFavourite(
            "LMB Spam", MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 0, 0, 50, false, 0, false, null);
        var lmbHold = FavouritePresetHelper.CreateMousePresetFavourite(
            "LMB Hold", MouseButtonKind.Left, MouseClickType.Hold, false, 0, 0, 0, 0, 100, false, 0, false, null);

        var conflict = PresetOverlapDetector.FindConflict(new[] { lmbSpam }, lmbHold, Array.Empty<MacroDefinition>(), "test");
        TestAssert.NotNull(conflict);
        TestAssert.Equal(1, conflict!.ExistingPresets.Count);
        TestAssert.Equal("LMB Spam", conflict.ExistingPresets[0].Name);
        TestAssert.Equal("LMB Hold", conflict.IncomingPreset.Name);
        TestAssert.Contains(conflict.OverlappingInputLabels, l => l == "Left Click");
    }

    public void OverlappingKeyboardPresets_DetectsSpaceConflict()
    {
        var jumpSpam = FavouritePresetHelper.CreateSpamPresetFavourite(
            "Jump Spam", KeySpace, 0, 0, 100, false, 0, false, null);
        var jumpHold = FavouritePresetHelper.CreateSpamPresetFavourite(
            "Jump Hold", KeySpace, 0, 0, 100, false, 0, false, null, holdKey: true);

        var conflict = PresetOverlapDetector.FindConflict(new[] { jumpSpam }, jumpHold, Array.Empty<MacroDefinition>(), "test");
        TestAssert.NotNull(conflict);
        TestAssert.Contains(conflict!.OverlappingInputLabels, l => l == "Space");
    }

    public void MacroOverlappingKeyboardAndMouse_ReportsAllExistingPresetsAndInputs()
    {
        var lmb = FavouritePresetHelper.CreateMousePresetFavourite(
            "OH - LMB", MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 0, 0, 50, false, 0, false, null);
        var jump = FavouritePresetHelper.CreateSpamPresetFavourite(
            "OH - Jump", KeySpace, 0, 0, 100, false, 0, false, null);

        var comboMacro = new MacroDefinition
        {
            Id = "macro-combo",
            Name = "Combo Macro",
            Events = new List<MacroEvent>
            {
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 0, 0, 0),
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 0, 0, 20),
                new(KeySpace, MacroKeyAction.Down, 20),
                new(KeySpace, MacroKeyAction.Up, 20),
                new(KeyF, MacroKeyAction.Down, 10),
                new(KeyF, MacroKeyAction.Up, 10)
            }
        };
        var macroFav = FavouritePresetHelper.CreateMacroFavourite("Combo", comboMacro, MacroPlaybackMode.Once, 1);

        var conflict = PresetOverlapDetector.FindConflict(new[] { lmb, jump }, macroFav, new[] { comboMacro }, "test");
        TestAssert.NotNull(conflict);
        TestAssert.Equal(2, conflict!.ExistingPresets.Count);
        TestAssert.Contains(conflict.OverlappingInputLabels, l => l == "Left Click");
        TestAssert.Contains(conflict.OverlappingInputLabels, l => l == "Space");
    }

    public void MacroScrollOverlap_DetectsVerticalScrollConflict()
    {
        var macroA = new MacroDefinition
        {
            Id = "m-scroll-a",
            Name = "Scroll A",
            Events = new List<MacroEvent> { MacroEvent.CreateMouseScroll(-120, false, 0, 0, 0) }
        };
        var macroB = new MacroDefinition
        {
            Id = "m-scroll-b",
            Name = "Scroll B",
            Events = new List<MacroEvent> { MacroEvent.CreateMouseScroll(120, false, 0, 0, 0) }
        };
        var macroC = new MacroDefinition
        {
            Id = "m-scroll-c",
            Name = "Scroll H",
            Events = new List<MacroEvent> { MacroEvent.CreateMouseScroll(120, true, 0, 0, 0) }
        };

        var favA = FavouritePresetHelper.CreateMacroFavourite("A", macroA, MacroPlaybackMode.Once, 1);
        var favB = FavouritePresetHelper.CreateMacroFavourite("B", macroB, MacroPlaybackMode.Once, 1);
        var favC = FavouritePresetHelper.CreateMacroFavourite("C", macroC, MacroPlaybackMode.Once, 1);

        var conflict = PresetOverlapDetector.FindConflict(new[] { favA }, favB, new[] { macroA, macroB, macroC }, "test");
        TestAssert.NotNull(conflict);
        TestAssert.Contains(conflict!.OverlappingInputLabels, l => l == "Vertical Scroll");

        TestAssert.Null(PresetOverlapDetector.FindConflict(new[] { favA }, favC, new[] { macroA, macroB, macroC }, "test"));
    }

    public async Task ScopedRelease_StoppingOneConcurrentEngineLeavesOthersHeld()
    {
        var sender = new RecordingInputSender();
        var focus = new AlwaysFocusedWindowService();

        using var holdRmb = new MouseSpamEngineService(sender, focus);
        using var spamLmb = new MouseSpamEngineService(sender, focus);
        using var spamSpace = new SpamEngineService(sender, focus);

        holdRmb.Start(new MouseSpamConfig(MouseButtonKind.Right, MouseClickType.Hold, false, 0, 0, 50, false, 0, false, null));
        spamLmb.Start(new MouseSpamConfig(MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 25, false, 0, false, null));
        spamSpace.Start(new SpamConfig(KeySpace, 25, false, 0, false, null));

        await Task.Delay(120);

        // Stop Left Click spammer; Right Hold and Space should remain undisturbed.
        spamLmb.Stop();
        TestAssert.Equal(0, sender.ReleaseAllCount);
        TestAssert.Equal(0, sender.Events.Count(e => e == "MouseUp:Right"));
        TestAssert.True(sender.Events.Count(e => e == "MouseDown:Right") == 1);

        // Stop Space spammer; Right Hold should STILL remain held.
        spamSpace.Stop();
        TestAssert.Equal(0, sender.ReleaseAllCount);
        TestAssert.Equal(0, sender.Events.Count(e => e == "MouseUp:Right"));

        // Finally stop Right Hold -> releases Right only.
        holdRmb.Stop();
        TestAssert.Equal(0, sender.ReleaseAllCount);
        TestAssert.Equal(1, sender.Events.Count(e => e == "MouseUp:Right"));
    }
}
