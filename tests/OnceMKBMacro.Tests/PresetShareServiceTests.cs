using System.IO;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;
using Drawing = System.Drawing;
using DrawingImaging = System.Drawing.Imaging;

namespace OnceMKBMacro.Tests;

public class PresetShareServiceTests
{
    private static byte[] CreateSmallPng()
    {
        using var bmp = new Drawing.Bitmap(32, 32, DrawingImaging.PixelFormat.Format32bppArgb);
        using var g = Drawing.Graphics.FromImage(bmp);
        g.Clear(Drawing.Color.MediumPurple);
        using var ms = new MemoryStream();
        bmp.Save(ms, DrawingImaging.ImageFormat.Png);
        return ms.ToArray();
    }

    public void ExportAndImport_RoundTripsAllConfigurationMacrosFavouritesAndIconOffline()
    {
        var shareService = new PresetShareService();
        var keyR = new KeyBinding(0x52, 0x13, false, "R");

        var macro = new MacroDefinition
        {
            Id = "orig-macro-1",
            Name = "Combat Combo",
            DefaultPlaybackMode = MacroPlaybackMode.RepeatCount,
            DefaultRepeatCount = 3,
            Events = new List<MacroEvent>
            {
                new(keyR, MacroKeyAction.Down, 0),
                new(keyR, MacroKeyAction.Up, 30),
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Down, 250, 300, 20),
                MacroEvent.CreateMouse(MouseButtonKind.Left, MacroKeyAction.Up, 250, 300, 15)
            }
        };

        var profile = new GameProfile
        {
            Id = "orig-prof-1",
            Name = "Black Desert",
            Notes = "Grind rotation",
            Configuration = new PresetConfiguration
            {
                Keyboard = new KeyboardPresetConfig
                {
                    TargetKey = keyR,
                    Minutes = 0,
                    Seconds = 1,
                    Milliseconds = 250,
                    RandomOffsetEnabled = true,
                    RandomOffsetMs = 20
                },
                Mouse = new MousePresetConfig
                {
                    MouseButton = MouseButtonKind.Right,
                    MouseClickType = MouseClickType.Double,
                    Milliseconds = 180,
                    UseFixedPosition = true,
                    FixedX = 640,
                    FixedY = 360
                },
                Macro = new MacroPresetConfig
                {
                    Macros = new List<MacroDefinition> { macro },
                    LastSelectedMacroId = macro.Id,
                    LastMacroPlaybackMode = MacroPlaybackMode.LoopUntilStopped,
                    LastMacroRepeatCount = 5,
                    RecordMouseInMacros = true,
                    ReplayMouseAtRecordedPosition = true
                },
                Favourites = new List<FavouriteItem>
                {
                    FavouritePresetHelper.CreateMacroFavourite("Combo Fav", macro, MacroPlaybackMode.RepeatCount, 3)
                }
            }
        };

        var png = CreateSmallPng();
        var encoded = shareService.ExportProfile(profile, "Firefox", "Black Desert", png);

        TestAssert.True(encoded.Succeeded, encoded.ErrorMessage ?? "Export failed.");
        TestAssert.True(encoded.FullCode.StartsWith("OMKB1:", StringComparison.Ordinal));
        TestAssert.True(encoded.IconIncluded);
        TestAssert.False(encoded.IconOmittedDueToSize);
        TestAssert.True(encoded.ShortPreview.Length < encoded.FullCode.Length, "Short preview should be shorter than complete share code.");

        var decoded = shareService.ImportCode(encoded.FullCode);
        TestAssert.True(decoded.Succeeded, decoded.ErrorMessage ?? "Import failed.");
        TestAssert.NotNull(decoded.ReconstructedProfile);
        TestAssert.NotNull(decoded.EmbeddedIconPngBytes);
        TestAssert.Equal("Black Desert", decoded.ReconstructedProfile!.Name);
        TestAssert.Equal("Firefox", decoded.SuggestedPlatformName);
        TestAssert.Equal("Black Desert", decoded.SuggestedTitleRule);
        TestAssert.True(decoded.ReconstructedProfile.IsSessionOnly, "Imported preset must default to session-only until user chooses Import and Save.");

        var cfg = decoded.ReconstructedProfile.Configuration;
        TestAssert.Equal("R", cfg.Keyboard.TargetKey!.DisplayName);
        TestAssert.Equal(1, cfg.Keyboard.Seconds);
        TestAssert.Equal(250, cfg.Keyboard.Milliseconds);
        TestAssert.Equal(MouseButtonKind.Right, cfg.Mouse.MouseButton);
        TestAssert.Equal(MouseClickType.Double, cfg.Mouse.MouseClickType);
        TestAssert.Equal(640, cfg.Mouse.FixedX);
        TestAssert.Equal(1, cfg.Macro.Macros.Count);
        TestAssert.Equal(4, cfg.Macro.Macros[0].Events.Count);
        TestAssert.Equal(1, cfg.Favourites.Count);
        // Verify macro IDs were regenerated AND favourite reference stayed linked to the new macro ID!
        TestAssert.False(cfg.Macro.Macros[0].Id == macro.Id);
        TestAssert.Equal(cfg.Macro.Macros[0].Id, cfg.Favourites[0].MacroId);
    }

    public void ImportCode_RejectsMalformedTamperedOversizedAndUnsupportedVersions()
    {
        var shareService = new PresetShareService();

        var empty = shareService.ImportCode("");
        TestAssert.False(empty.Succeeded);

        var badPrefix = shareService.ImportCode("NOTACODE:abc");
        TestAssert.False(badPrefix.Succeeded);

        var futureVersion = shareService.ImportCode("OMKB2:AAAA");
        TestAssert.False(futureVersion.Succeeded);
        TestAssert.Equal(2, futureVersion.UnsupportedVersion);

        var oversized = shareService.ImportCode("OMKB1:" + new string('A', PresetShareService.MaxEncodedCodeLength + 50));
        TestAssert.False(oversized.Succeeded);

        var profile = new GameProfile { Name = "Tamper Test", Configuration = PresetConfiguration.CreateDefault() };
        var valid = shareService.ExportProfile(profile);
        TestAssert.True(valid.Succeeded);

        // Flip a character near the end of the payload to corrupt compressed data / SHA-256 checksum.
        var chars = valid.FullCode.ToCharArray();
        chars[^2] = chars[^2] == 'A' ? 'B' : 'A';
        var tampered = new string(chars);

        var tamperedResult = shareService.ImportCode(tampered);
        TestAssert.False(tamperedResult.Succeeded);
    }

    public void ExportProfile_OmitsOversizedIconGracefully()
    {
        var shareService = new PresetShareService();
        var profile = new GameProfile { Name = "Large Icon Test", Configuration = PresetConfiguration.CreateDefault() };
        var oversizedFakeIcon = new byte[PresetShareService.MaxEmbeddedIconBytes + 1024];
        oversizedFakeIcon[0] = 0x89;
        oversizedFakeIcon[1] = 0x50;
        oversizedFakeIcon[2] = 0x4E;
        oversizedFakeIcon[3] = 0x47;
        oversizedFakeIcon[4] = 0x0D;
        oversizedFakeIcon[5] = 0x0A;
        oversizedFakeIcon[6] = 0x1A;
        oversizedFakeIcon[7] = 0x0A;

        var encoded = shareService.ExportProfile(profile, iconPngBytes: oversizedFakeIcon);
        TestAssert.True(encoded.Succeeded);
        TestAssert.False(encoded.IconIncluded);
        TestAssert.True(encoded.IconOmittedDueToSize);

        var decoded = shareService.ImportCode(encoded.FullCode);
        TestAssert.True(decoded.Succeeded);
        TestAssert.True(decoded.EmbeddedIconPngBytes is null);
    }

    public void ExportAndImport_PreservesKeyboardAndMouseHoldModes()
    {
        var shareService = new PresetShareService();
        var keyW = new KeyBinding(0x57, 0x11, false, "W");
        var profile = new GameProfile
        {
            Name = "Hold Share Test",
            Configuration = new PresetConfiguration
            {
                Keyboard = new KeyboardPresetConfig { TargetKey = keyW, HoldKey = true },
                Mouse = new MousePresetConfig { MouseButton = MouseButtonKind.Right, MouseClickType = MouseClickType.Hold },
                Macro = MacroPresetConfig.CreateDefault(),
                Favourites = new List<FavouriteItem>
                {
                    FavouritePresetHelper.CreateSpamPresetFavourite("Hold W", keyW, 0, 0, 100, false, 0, false, null, holdKey: true)
                }
            }
        };

        var encoded = shareService.ExportProfile(profile);
        TestAssert.True(encoded.Succeeded, encoded.ErrorMessage ?? "Export failed.");

        var decoded = shareService.ImportCode(encoded.FullCode);
        TestAssert.True(decoded.Succeeded, decoded.ErrorMessage ?? "Import failed.");
        TestAssert.True(decoded.ReconstructedProfile!.Configuration.Keyboard.HoldKey);
        TestAssert.Equal(MouseClickType.Hold, decoded.ReconstructedProfile.Configuration.Mouse.MouseClickType);
        TestAssert.True(decoded.ReconstructedProfile.Configuration.Favourites[0].HoldKey);
    }

    public void ExportAndImport_PreservesAdvancedMouseMacroActionsAndSpeed()
    {
        var shareService = new PresetShareService();
        var profile = new GameProfile
        {
            Id = "prof-adv-share",
            Name = "Mouse Action Macro",
            Configuration = new PresetConfiguration
            {
                Macro = new MacroPresetConfig
                {
                    MouseRecordMode = MouseRecordMode.ExactPath,
                    MacroCoordinateMode = MacroCoordinateMode.WindowRelative,
                    LastMacroPlaybackSpeed = 1.5,
                    Macros =
                    [
                        new MacroDefinition
                        {
                            Id = "m-adv",
                            Name = "ScrollPath",
                            DefaultPlaybackSpeed = 2.0,
                            CoordinateMode = MacroCoordinateMode.WindowRelative,
                            Events =
                            [
                                MacroEvent.CreateMouseMove(15, 25, 0, isWindowRelative: true),
                                MacroEvent.CreateMouseScroll(-120, false, 15, 25, 30, isWindowRelative: true)
                            ]
                        }
                    ]
                }
            }
        };

        var encoded = shareService.ExportProfile(profile);
        TestAssert.True(encoded.Succeeded, encoded.ErrorMessage ?? "Export failed.");

        var decoded = shareService.ImportCode(encoded.FullCode);
        TestAssert.True(decoded.Succeeded, decoded.ErrorMessage ?? "Import failed.");
        var cfg = decoded.ReconstructedProfile!.Configuration.Macro;
        TestAssert.Equal(MouseRecordMode.ExactPath, cfg.MouseRecordMode);
        TestAssert.Equal(MacroCoordinateMode.WindowRelative, cfg.MacroCoordinateMode);
        TestAssert.Equal(1.5, cfg.LastMacroPlaybackSpeed);
        TestAssert.Equal(2, cfg.Macros[0].Events.Count);
        TestAssert.Equal(2.0, cfg.Macros[0].DefaultPlaybackSpeed);
    }
}
