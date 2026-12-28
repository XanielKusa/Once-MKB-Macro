using System.Windows.Threading;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class ApplicationDetectionTests
{
    public void Resolver_RecognizesFriendlyNamesForBrowsersCloudAndGames()
    {
        TestAssert.Equal("Firefox", ApplicationMetadataResolver.ResolveFriendlyName("firefox", @"C:\Program Files\Mozilla Firefox\firefox.exe", "Firefox", "Firefox"));
        TestAssert.Equal("Google Chrome", ApplicationMetadataResolver.ResolveFriendlyName("chrome", @"C:\Program Files\Google\Chrome\Application\chrome.exe", "Google Chrome", "Google Chrome"));
        TestAssert.Equal("GeForce NOW", ApplicationMetadataResolver.ResolveFriendlyName("geforcenowstreamer", null, null, null));
        TestAssert.Equal("Final Fantasy XIV", ApplicationMetadataResolver.ResolveFriendlyName("ffxiv_dx11", null, null, null));
        TestAssert.Equal("Black Desert", ApplicationMetadataResolver.ResolveFriendlyName("blackdesert64", null, null, null));
        TestAssert.Equal("My Custom Game", ApplicationMetadataResolver.ResolveFriendlyName("mygame", @"C:\Games\mygame.exe", "My Custom Game", "Game"));
    }

    public void Resolver_IdentifiesMultiGamePlatformsReliably()
    {
        TestAssert.True(ApplicationMetadataResolver.IsMultiGamePlatform("firefox"));
        TestAssert.True(ApplicationMetadataResolver.IsMultiGamePlatform("chrome"));
        TestAssert.True(ApplicationMetadataResolver.IsMultiGamePlatform("msedge"));
        TestAssert.True(ApplicationMetadataResolver.IsMultiGamePlatform("geforcenowstreamer"));
        TestAssert.True(ApplicationMetadataResolver.IsMultiGamePlatform("boosteroid"));

        TestAssert.False(ApplicationMetadataResolver.IsMultiGamePlatform("ffxiv_dx11"));
        TestAssert.False(ApplicationMetadataResolver.IsMultiGamePlatform("blackdesert64"));
        TestAssert.False(ApplicationMetadataResolver.IsMultiGamePlatform("notepad"));
    }

    public void DetectionService_RetainsLastExternalApp_WhenOwnWindowFocusedOrWindowCloses()
    {
        using var service = new ApplicationDetectionService(Dispatcher.CurrentDispatcher);
        var ownPid = (uint)Environment.ProcessId;

        var firefox = new DetectedAppInfo(
            new IntPtr(101),
            ownPid + 10,
            "firefox",
            "firefox.exe",
            @"C:\Program Files\Mozilla Firefox\firefox.exe",
            "Firefox",
            "RuneScape — Mozilla Firefox",
            IsMultiGamePlatform: true);

        var active = service.ApplyDetectedSnapshot(firefox);
        TestAssert.NotNull(active);
        TestAssert.Equal("Firefox", active!.DisplayName);

        // Simulate Once MKB Macro itself becoming the foreground window.
        var selfCandidate = new DetectedAppInfo(
            new IntPtr(202),
            ownPid,
            "Once MKB Macro",
            "Once MKB Macro.exe",
            null,
            "Once MKB Macro",
            "Once MKB Macro",
            IsMultiGamePlatform: false);

        var afterSelfFocus = service.ApplyDetectedSnapshot(selfCandidate);
        TestAssert.NotNull(afterSelfFocus);
        TestAssert.Equal("Firefox", afterSelfFocus!.DisplayName);
        TestAssert.Equal(firefox.WindowHandle, afterSelfFocus.WindowHandle);

        // Simulate the retained window closing.
        var afterClose = service.MarkRetainedAppClosedIfNeeded(_ => false);
        TestAssert.NotNull(afterClose);
        TestAssert.False(afterClose!.IsWindowOpen);

        // Switching to a native game updates the active external target.
        var nativeGame = new DetectedAppInfo(
            new IntPtr(303),
            ownPid + 20,
            "ffxiv_dx11",
            "ffxiv_dx11.exe",
            @"C:\Games\ffxiv_dx11.exe",
            "Final Fantasy XIV",
            "FINAL FANTASY XIV",
            IsMultiGamePlatform: false);

        var afterSwitch = service.ApplyDetectedSnapshot(nativeGame);
        TestAssert.NotNull(afterSwitch);
        TestAssert.Equal("Final Fantasy XIV", afterSwitch!.DisplayName);
        TestAssert.True(afterSwitch.IsWindowOpen);
    }
}
