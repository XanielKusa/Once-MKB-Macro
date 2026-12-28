using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class PresetDetailFormatterTests
{
    private static readonly KeyBinding KeyF = new(0x46, 0x21, false, "F");
    private static readonly KeyBinding KeyCtrl = new(0xA2, 0x1D, false, "Ctrl");
    private static readonly KeyBinding KeyC = new(0x43, 0x2E, false, "C");

    public void KeyboardRepeatAndHold_FormatClearButtonHoldAndGapDetails()
    {
        var repeatFav = FavouritePresetHelper.CreateSpamPresetFavourite(
            "Harvest", KeyF, 0, 0, 100, true, 15, true, "MyMMO", holdKey: false);

        var repeatDetails = PresetDetailFormatter.BuildDetails(repeatFav);
        TestAssert.Equal("KEYBOARD", repeatDetails.KindBadge);
        TestAssert.Equal("F", repeatDetails.PrimaryButtonLabel);
        TestAssert.Equal("REPEAT", repeatDetails.ModeBadge);
        TestAssert.True(repeatDetails.HoldSummary.Contains("25 ms", StringComparison.Ordinal));
        TestAssert.True(repeatDetails.GapSummary.Contains("75 ms", StringComparison.Ordinal));
        TestAssert.True(repeatDetails.GapSummary.Contains("85 ms – 115 ms", StringComparison.Ordinal));
        TestAssert.Equal("Focus target: MyMMO", repeatDetails.ExtraInfo);

        var holdFav = FavouritePresetHelper.CreateSpamPresetFavourite(
            "Auto Hold F", KeyF, 0, 0, 100, false, 0, false, null, holdKey: true);

        var holdDetails = PresetDetailFormatter.BuildDetails(holdFav);
        TestAssert.Equal("HOLD", holdDetails.ModeBadge);
        TestAssert.True(holdDetails.HoldSummary.Contains("continuously", StringComparison.OrdinalIgnoreCase));
        TestAssert.True(holdDetails.GapSummary.Contains("No repeat gap", StringComparison.OrdinalIgnoreCase));
    }

    public void MouseSingleDoubleAndHold_FormatClearButtonHoldGapAndCoordinates()
    {
        var singleFav = FavouritePresetHelper.CreateMousePresetFavourite(
            "LMB", MouseButtonKind.Left, MouseClickType.Single, true, 100, 200, 0, 0, 100, false, 0, false, null);
        var singleDetails = PresetDetailFormatter.BuildDetails(singleFav);
        TestAssert.Equal("MOUSE", singleDetails.KindBadge);
        TestAssert.Equal("Left Click", singleDetails.PrimaryButtonLabel);
        TestAssert.True(singleDetails.IsMousePrimary);
        TestAssert.Equal("SINGLE CLICK", singleDetails.ModeBadge);
        TestAssert.True(singleDetails.ExtraInfo!.Contains("(100, 200)", StringComparison.Ordinal));

        var doubleFav = FavouritePresetHelper.CreateMousePresetFavourite(
            "RMB Dbl", MouseButtonKind.Right, MouseClickType.Double, false, 0, 0, 0, 0, 120, false, 0, false, null);
        var doubleDetails = PresetDetailFormatter.BuildDetails(doubleFav);
        TestAssert.Equal("DOUBLE CLICK", doubleDetails.ModeBadge);
        TestAssert.True(doubleDetails.HoldSummary.Contains("2×", StringComparison.Ordinal));

        var holdFav = FavouritePresetHelper.CreateMousePresetFavourite(
            "Hold Aim", MouseButtonKind.Right, MouseClickType.Hold, false, 0, 0, 0, 0, 100, false, 0, false, null);
        var holdDetails = PresetDetailFormatter.BuildDetails(holdFav);
        TestAssert.Equal("HOLD", holdDetails.ModeBadge);
        TestAssert.True(holdDetails.GapSummary.Contains("No repeat gap", StringComparison.OrdinalIgnoreCase));
    }

    public void MacroSteps_ComputesExactHoldDurationsGapsAndOverlaps()
    {
        var sequentialMacro = new MacroDefinition
        {
            Name = "Sell & Click",
            Events = new List<MacroEvent>
            {
                new(KeyF, MacroKeyAction.Down, 0),
                new(KeyF, MacroKeyAction.Up, 65),
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 500, 300, 420),
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 500, 300, 40)
            }
        };

        var details = PresetDetailFormatter.BuildMacroDetails(
            sequentialMacro.Name, sequentialMacro, MacroPlaybackMode.LoopUntilStopped, 1, replayMousePositions: true);

        TestAssert.Equal("LOOP UNTIL STOPPED", details.ModeBadge);
        TestAssert.Equal(2, details.Steps.Count);

        TestAssert.Equal("F", details.Steps[0].InputLabel);
        TestAssert.False(details.Steps[0].IsMouse);
        TestAssert.Equal(65L, details.Steps[0].HoldDurationMs);
        TestAssert.False(details.Steps[0].HasGap);

        TestAssert.Equal("Left Click", details.Steps[1].InputLabel);
        TestAssert.True(details.Steps[1].IsMouse);
        TestAssert.Equal("(500, 300)", details.Steps[1].PositionText);
        TestAssert.Equal(40L, details.Steps[1].HoldDurationMs);
        TestAssert.Equal(420L, details.Steps[1].GapBeforeMs);
        TestAssert.Equal("Gap: 420 ms", details.Steps[1].GapLabel);

        // Overlapping chord: Ctrl down -> 20ms -> C down -> 50ms -> C up -> 30ms -> Ctrl up
        var chordEvents = new List<MacroEvent>
        {
            new(KeyCtrl, MacroKeyAction.Down, 0),
            new(KeyC, MacroKeyAction.Down, 20),
            new(KeyC, MacroKeyAction.Up, 50),
            new(KeyCtrl, MacroKeyAction.Up, 30)
        };

        var chordSteps = PresetDetailFormatter.BuildMacroSteps(chordEvents);
        TestAssert.Equal(2, chordSteps.Count);
        TestAssert.Equal(100L, chordSteps[0].HoldDurationMs); // Ctrl held 0 -> 100
        TestAssert.Equal(50L, chordSteps[1].HoldDurationMs);   // C held 20 -> 70
        TestAssert.True(chordSteps[1].GapBeforeMs < 0);
        TestAssert.True(chordSteps[1].GapLabel!.Contains("Overlap", StringComparison.Ordinal));
    }
}
