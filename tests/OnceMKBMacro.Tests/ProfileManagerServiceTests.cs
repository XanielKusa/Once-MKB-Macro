using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class ProfileManagerServiceTests
{
    private static DetectedAppInfo MakeFirefox(string title = "New Tab — Mozilla Firefox") => new(
        new IntPtr(10), 1001, "firefox", "firefox.exe", @"C:\Program Files\Mozilla Firefox\firefox.exe",
        "Firefox", title, IsMultiGamePlatform: true);

    private static DetectedAppInfo MakeGeForceNow(string title = "GeForce NOW") => new(
        new IntPtr(20), 2002, "geforcenowstreamer", "geforcenowstreamer.exe", @"C:\Program Files\NVIDIA\GeForceNOW\geforcenowstreamer.exe",
        "GeForce NOW", title, IsMultiGamePlatform: true);

    private static DetectedAppInfo MakeNativeGame(string title = "Black Desert") => new(
        new IntPtr(30), 3003, "blackdesert64", "blackdesert64.exe", @"C:\Games\BlackDesert\blackdesert64.exe",
        "Black Desert", title, IsMultiGamePlatform: false);

    public void NativeApp_AutoMatchesWhenUnique_AndPromptsWhenMultipleProfilesExist()
    {
        var manager = new ProfileManagerService();
        var nativeApp = MakeNativeGame();
        var platform = manager.GetOrRegisterPlatform(nativeApp, "native_bdo.png");

        var p1 = manager.CreateProfile("BDO Grinding", platform, new ProfileIconInfo(), null, false);
        var matchUnique = manager.ResolveMatchesForApp(nativeApp);

        TestAssert.Equal(ProfileMatchStatus.UniqueMatch, matchUnique.Status);
        TestAssert.Equal(p1.Id, matchUnique.RecommendedProfileId);

        // Add a second profile for the same native app -> ambiguous, should not guess.
        _ = manager.CreateProfile("BDO Lifeskilling", platform, new ProfileIconInfo(), null, false);
        var matchMultiple = manager.ResolveMatchesForApp(nativeApp);

        TestAssert.Equal(ProfileMatchStatus.AmbiguousMultipleProfiles, matchMultiple.Status);
        TestAssert.Equal(2, matchMultiple.MatchingAssociations.Count);
        TestAssert.True(matchMultiple.RecommendedProfileId is null);
    }

    public void MultiGamePlatform_NeverSilentlyAutoSelectsWithoutTitleRule()
    {
        var manager = new ProfileManagerService();
        var firefox = MakeFirefox("Gaming Portal — Mozilla Firefox");
        var platform = manager.GetOrRegisterPlatform(firefox, "native_ff.png");

        var game1 = manager.CreateProfile("Browser MMO A", platform, new ProfileIconInfo(), "MMO Alpha", usePlatformOverlay: true);
        _ = manager.CreateProfile("Browser MMO B", platform, new ProfileIconInfo(), "MMO Beta", usePlatformOverlay: true);

        // Ambiguous tab title: must require manual selection.
        var ambiguous = manager.ResolveMatchesForApp(firefox);
        TestAssert.Equal(ProfileMatchStatus.AmbiguousMultipleProfiles, ambiguous.Status);
        TestAssert.True(ambiguous.RecommendedProfileId is null);

        // Specific tab title matching one rule: recommends the matching game!
        var matchingTab = MakeFirefox("Play MMO Alpha Online — Mozilla Firefox");
        var resolved = manager.ResolveMatchesForApp(matchingTab);
        TestAssert.Equal(ProfileMatchStatus.TitleRuleMatch, resolved.Status);
        TestAssert.Equal(game1.Id, resolved.RecommendedProfileId);
    }

    public void ReusePresetAcrossPlatforms_SharesConfigurationWithoutDuplication_AndCanFork()
    {
        var manager = new ProfileManagerService();
        var firefoxPlat = manager.GetOrRegisterPlatform(MakeFirefox(), "native_ff.png");
        var gfnPlat = manager.GetOrRegisterPlatform(MakeGeForceNow(), "native_gfn.png");

        var keyF = new KeyBinding(0x46, 0x21, false, "F");
        var config = PresetConfiguration.CreateDefault();
        config.Keyboard.TargetKey = keyF;
        config.Keyboard.Milliseconds = 175;

        var profile = manager.CreateProfile("Final Fantasy XIV", firefoxPlat, new ProfileIconInfo(), null, true, config);
        manager.LinkProfileToPlatform(profile.Id, gfnPlat, null, true);

        TestAssert.Equal(1, manager.Profiles.Count);
        TestAssert.Equal(2, manager.GetLinkedPlatformCount(profile.Id));

        // Modifying the shared preset is immediately visible when resolved from the second platform.
        profile.Configuration.Keyboard.Milliseconds = 250;
        var viaGfn = manager.ResolveMatchesForApp(MakeGeForceNow());
        var linkedProfileId = viaGfn.MatchingAssociations[0].ProfileId;
        var resolvedProfile = manager.Profiles.First(p => p.Id == linkedProfileId);
        TestAssert.Equal(250, resolvedProfile.Configuration.Keyboard.Milliseconds);

        // Forking on GeForce NOW creates an independent copy without altering Firefox's profile.
        var forked = manager.ForkProfileForPlatform(profile.Id, gfnPlat, "FFXIV (GeForce NOW)");
        forked.Configuration.Keyboard.Milliseconds = 90;

        TestAssert.Equal(2, manager.Profiles.Count);
        TestAssert.Equal(250, profile.Configuration.Keyboard.Milliseconds);
        TestAssert.Equal(90, forked.Configuration.Keyboard.Milliseconds);
    }

    public void SessionOnlyProfile_IsExcludedFromPersistence_UntilSavedPermanently()
    {
        var manager = new ProfileManagerService();
        var firefoxPlat = manager.GetOrRegisterPlatform(MakeFirefox(), "native_ff.png");

        var sessionProfile = manager.CreateProfile(
            "Imported Raid Preset",
            firefoxPlat,
            new ProfileIconInfo(),
            null,
            true,
            PresetConfiguration.CreateDefault(),
            isSessionOnly: true);

        var settingsSnapshot = AppSettings.CreateDefault();
        manager.WriteToSettings(settingsSnapshot);

        TestAssert.Empty(settingsSnapshot.Profiles);
        TestAssert.Empty(settingsSnapshot.PlatformAssociations);

        // Now save permanently -> included in persisted settings.
        manager.SaveSessionProfilePermanently(sessionProfile.Id);
        manager.WriteToSettings(settingsSnapshot);

        TestAssert.Equal(1, settingsSnapshot.Profiles.Count);
        TestAssert.Equal(1, settingsSnapshot.PlatformAssociations.Count);
    }
}
