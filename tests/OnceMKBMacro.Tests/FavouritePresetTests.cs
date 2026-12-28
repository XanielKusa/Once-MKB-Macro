using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class FavouritePresetTests
{
    private static readonly KeyBinding KeyF = new(0x46, 0x21, false, "F");
    private static readonly KeyBinding KeyF6 = new(0x75, 0x40, false, "F6");
    private static readonly KeyBinding KeyF8 = new(0x77, 0x42, false, "F8");

    public void CreateFavourites_GeneratesReadableSummaries()
    {
        var keyOnly = FavouritePresetHelper.CreateKeyFavourite(null, KeyF);
        TestAssert.Equal("Key: F", keyOnly.Name);
        TestAssert.Equal("KEY", keyOnly.KindBadge);
        TestAssert.Equal("Key: F", keyOnly.Summary);

        var preset = FavouritePresetHelper.CreateSpamPresetFavourite(
            null,
            KeyF,
            0,
            0,
            150,
            true,
            25,
            true,
            "MyMMO");

        TestAssert.Equal("KEYBOARD", preset.KindBadge);
        TestAssert.True(preset.Name.Contains("150 ms", StringComparison.Ordinal));
        TestAssert.True(preset.Summary.Contains("±25 ms", StringComparison.Ordinal));
        TestAssert.True(preset.Summary.Contains("MyMMO", StringComparison.Ordinal));
    }

    public void ValidateFavouriteLoad_RejectsTriggerConflict()
    {
        var conflictingFav = FavouritePresetHelper.CreateKeyFavourite("Bad Key", KeyF6);

        var (isValid, error) = FavouritePresetHelper.ValidateFavouriteLoad(
            conflictingFav,
            KeyF6,
            KeyF8);

        TestAssert.False(isValid);
        TestAssert.NotNull(error);
    }

    public void ValidateFavouriteLoad_AcceptsValidKeyFavourite()
    {
        var validFav = FavouritePresetHelper.CreateKeyFavourite("Collect", KeyF);

        var (isValid, error) = FavouritePresetHelper.ValidateFavouriteLoad(
            validFav,
            KeyF6,
            KeyF8);

        TestAssert.True(isValid);
        TestAssert.Null(error);
    }

    public void CreateMousePreset_GeneratesReadableSummaryAndValidates()
    {
        var mouseFav = FavouritePresetHelper.CreateMousePresetFavourite(
            null,
            MouseButtonKind.Right,
            MouseClickType.Double,
            true,
            120,
            240,
            0,
            0,
            150,
            true,
            20,
            false,
            null);

        TestAssert.Equal("MOUSE", mouseFav.KindBadge);
        TestAssert.True(mouseFav.Summary.Contains("Right Click (Double)", StringComparison.Ordinal));
        TestAssert.True(mouseFav.Summary.Contains("(120, 240)", StringComparison.Ordinal));

        var (isValid, error) = FavouritePresetHelper.ValidateFavouriteLoad(mouseFav, KeyF6, KeyF8);
        TestAssert.True(isValid);
        TestAssert.Null(error);
    }

    public void HoldPresets_GenerateReadableHoldSummaries()
    {
        var kbHold = FavouritePresetHelper.CreateSpamPresetFavourite(
            null,
            KeyF,
            0,
            0,
            100,
            false,
            0,
            true,
            "MyMMO",
            holdKey: true);

        TestAssert.Equal("F • Hold", kbHold.Name);
        TestAssert.True(kbHold.HoldKey);
        TestAssert.Equal("F • Hold • MyMMO", kbHold.Summary);

        var mouseHold = FavouritePresetHelper.CreateMousePresetFavourite(
            null,
            MouseButtonKind.Left,
            MouseClickType.Hold,
            true,
            50,
            75,
            0,
            0,
            100,
            false,
            0,
            false,
            null);

        TestAssert.Equal("Left Click • Hold", mouseHold.Name);
        TestAssert.Equal("Left Click (Hold) @ (50, 75)", mouseHold.Summary);
    }
}
