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

    public void Resolver_IgnoresExplorerShellOverlays_ButAllowsRealFileExplorer()
    {
        TestAssert.True(ApplicationMetadataResolver.IsIgnoredShellProcess("explorer", "XamlExplorerHostIslandWindow"));
        TestAssert.True(ApplicationMetadataResolver.IsIgnoredShellProcess("explorer", "MultitaskingViewFrame"));
        TestAssert.True(ApplicationMetadataResolver.IsIgnoredShellProcess("explorer", "TaskSwitcherWnd"));
        TestAssert.True(ApplicationMetadataResolver.IsIgnoredShellProcess("explorer", "ForegroundStaging"));
        TestAssert.True(ApplicationMetadataResolver.IsIgnoredShellProcess("explorer", string.Empty));
        TestAssert.True(ApplicationMetadataResolver.IsIgnoredShellProcess("explorer", null));

        // Real File Explorer folder window must still be recognized.
        TestAssert.False(ApplicationMetadataResolver.IsIgnoredShellProcess("explorer", "CabinetWClass"));
        TestAssert.False(ApplicationMetadataResolver.IsIgnoredShellProcess("explorer", "ExploreWClass"));

        // Non-explorer Alt+Tab overlay class must also be ignored.
        TestAssert.True(ApplicationMetadataResolver.IsIgnoredShellProcess("SomeHost", "MultitaskingViewFrame"));
    }

    public void Resolver_UnifiesAllGeForceNowProcesses()
    {
        var variants = new[] { "GeForceNOW", "GeForceNOWStreamer", "GeForceNOWContainer", "GeForceNOWCEF" };
        foreach (var proc in variants)
        {
            TestAssert.Equal("GeForce NOW", ApplicationMetadataResolver.ResolveFriendlyName(proc, null, null, null));
            TestAssert.True(ApplicationMetadataResolver.IsMultiGamePlatform(proc));
            TestAssert.True(ApplicationMetadataResolver.AreSamePlatformFamily("GeForceNOW", proc));
        }

        TestAssert.False(ApplicationMetadataResolver.AreSamePlatformFamily("GeForceNOW", "firefox"));
    }

    public void ProfileManager_MatchesGeForceNowStreamerToLauncherPlatform()
    {
        var manager = new ProfileManagerService();
        var launcher = new DetectedAppInfo(
            new IntPtr(10),
            1000,
            "GeForceNOW",
            "GeForceNOW.exe",
            @"C:\Users\Test\AppData\Local\NVIDIA Corporation\GeForceNOW\CEF\GeForceNOW.exe",
            "GeForce NOW",
            "GeForce NOW",
            IsMultiGamePlatform: true);

        var platform = manager.GetOrRegisterPlatform(launcher);
        manager.CreateProfile(
            "Cyberpunk 2077",
            platform,
            new ProfileIconInfo(),
            windowTitleContains: null,
            usePlatformOverlay: true);

        var streamer = new DetectedAppInfo(
            new IntPtr(20),
            2000,
            "GeForceNOWStreamer",
            "GeForceNOWStreamer.exe",
            @"C:\Users\Test\AppData\Local\NVIDIA Corporation\GeForceNOW\CEF\GeForceNOWStreamer.exe",
            "GeForce NOW",
            "Cyberpunk 2077 on GeForce NOW",
            IsMultiGamePlatform: true);

        var result = manager.ResolveMatchesForApp(streamer);
        TestAssert.NotNull(result.Platform);
        TestAssert.Equal(platform.Id, result.Platform!.Id);
        TestAssert.Equal(1, result.MatchingAssociations.Count);
    }
}
