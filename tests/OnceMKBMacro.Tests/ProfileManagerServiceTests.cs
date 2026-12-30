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

    public void ProfileEditorViewModel_IsCreateNewMode_IsReadWriteAndTogglesCleanly()
    {
        var prop = typeof(OnceMKBMacro.ViewModels.ProfileEditorViewModel)
            .GetProperty(nameof(OnceMKBMacro.ViewModels.ProfileEditorViewModel.IsCreateNewMode));
        TestAssert.NotNull(prop);
        TestAssert.True(prop!.CanWrite && prop.GetSetMethod(nonPublic: false) is not null,
            "IsCreateNewMode must have a public setter for WPF TwoWay RadioButton.IsChecked binding.");

        var manager = new ProfileManagerService();
        using var vm = new OnceMKBMacro.ViewModels.ProfileEditorViewModel(
            System.Windows.Threading.Dispatcher.CurrentDispatcher,
            new OnlineGameSearchService(),
            new IconService(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"oncemkb_pedit_{Guid.NewGuid():N}")),
            MakeFirefox(),
            null,
            null,
            Array.Empty<GameProfile>(),
            manager);

        TestAssert.True(vm.IsCreateNewMode);
        TestAssert.False(vm.IsLinkExistingMode);

        vm.IsLinkExistingMode = true;
        TestAssert.False(vm.IsCreateNewMode);
        TestAssert.True(vm.IsLinkExistingMode);

        vm.IsCreateNewMode = true;
        TestAssert.True(vm.IsCreateNewMode);
        TestAssert.False(vm.IsLinkExistingMode);

        vm.SetNoticeMessage("No other saved profiles exist to link yet.");
        TestAssert.True(vm.HasValidationMessage);
    }

    public void IconChoiceItem_RaisesPropertyChangedForPreviewImageAndCacheFile()
    {
        var item = new OnceMKBMacro.ViewModels.IconChoiceItem
        {
            Label = "Steam Header",
            Provider = "Steam"
        };

        var raised = new List<string>();
        item.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is not null)
            {
                raised.Add(e.PropertyName);
            }
        };

        item.CachedFileName = "online_test.png";
        item.PreviewImage = new System.Windows.Media.DrawingImage();

        TestAssert.True(raised.Contains(nameof(OnceMKBMacro.ViewModels.IconChoiceItem.CachedFileName)));
        TestAssert.True(raised.Contains(nameof(OnceMKBMacro.ViewModels.IconChoiceItem.PreviewImage)));
    }

    public void MainViewModel_ManageProfilesListsOpensDeletesAndPersists()
    {
        var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"oncemkb_mgr_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStoreService(tempFile);
            var settings = AppSettings.CreateDefault();
            var profileMgr = new ProfileManagerService();
            var gfn = profileMgr.GetOrRegisterPlatform(new DetectedAppInfo(
                new IntPtr(10), 100, "GeForceNOW", "GeForceNOW.exe", null, "GeForce NOW", "GeForce NOW", true));
            var p1 = profileMgr.CreateProfile("Once Human", gfn, new ProfileIconInfo(), null, true);
            var p2 = profileMgr.CreateProfile("Cyberpunk 2077", gfn, new ProfileIconInfo(), "Cyberpunk", true);
            profileMgr.WriteToSettings(settings);
            store.Save(settings);

            var vm = CreateTestMainViewModel(store);
            var list = vm.GetAllSavedProfilesOverview();
            TestAssert.Equal(2, list.Count);
            TestAssert.Equal(2, vm.SavedFocusedProfilesCount);
            TestAssert.True(list.Any(i => i.Name == "Once Human" && i.LinkedPlatformsSummary.Contains("GeForce NOW")));
            TestAssert.True(list.Any(i => i.Name == "Cyberpunk 2077" && i.LinkedPlatformsSummary.Contains("Cyberpunk")));

            vm.SelectProfileById(p1.Id);
            TestAssert.Equal(p1.Id, vm.ActiveProfile?.Id);
            TestAssert.True(vm.GetAllSavedProfilesOverview().First(i => i.ProfileId == p1.Id).IsActive);

            // Delete inactive profile
            TestAssert.True(vm.DeleteProfileById(p2.Id));
            TestAssert.Equal(1, vm.SavedFocusedProfilesCount);
            TestAssert.Equal(p1.Id, vm.ActiveProfile?.Id);

            // Delete active profile
            TestAssert.True(vm.DeleteProfileById(p1.Id));
            TestAssert.Equal(0, vm.SavedFocusedProfilesCount);
            TestAssert.Null(vm.ActiveProfile);

            // Verify persisted across reload
            var vm2 = CreateTestMainViewModel(store);
            TestAssert.Equal(0, vm2.SavedFocusedProfilesCount);
            TestAssert.Empty(vm2.GetAllSavedProfilesOverview());
        }
        finally
        {
            if (System.IO.File.Exists(tempFile)) System.IO.File.Delete(tempFile);
        }
    }

    public void MainViewModel_CopyAndMovePresetsFromGeneral_AndCopyOnCreate()
    {
        var tempFile = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"oncemkb_genxfer_{Guid.NewGuid():N}.json");
        try
        {
            var store = new SettingsStoreService(tempFile);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();

            var macro = new MacroDefinition
            {
                Id = "gen-macro-1",
                Name = "Open Box Spam",
                DefaultPlaybackMode = MacroPlaybackMode.LoopUntilStopped,
                Events = new List<MacroEvent>
                {
                    new(KeyBindingFactory.FromVirtualKey(0x46), MacroKeyAction.Down, 0),
                    new(KeyBindingFactory.FromVirtualKey(0x46), MacroKeyAction.Up, 50)
                }
            };
            general.Macro.Macros.Add(macro);
            general.Macro.LastSelectedMacroId = macro.Id;

            var macroFav = new FavouriteItem
            {
                Id = "gen-fav-macro",
                Name = "OH - Open Box",
                Kind = FavouriteKind.Macro,
                MacroId = macro.Id,
                MacroPlaybackMode = MacroPlaybackMode.LoopUntilStopped,
                CustomTriggerHotkey = KeyBindingFactory.FromVirtualKey(0x76) // F7
            };
            var mouseFav = new FavouriteItem
            {
                Id = "gen-fav-mouse",
                Name = "GFN AFK",
                Kind = FavouriteKind.MousePreset,
                MouseButton = MouseButtonKind.Left,
                MouseClickType = MouseClickType.Single,
                Milliseconds = 500
            };
            general.Favourites.Add(macroFav);
            general.Favourites.Add(mouseFav);
            general.Focus.TargetWindowProcessName = "oldwindow";
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            var vm = CreateTestMainViewModel(store);
            TestAssert.Equal(2, vm.GeneralFavouritesCount);
            TestAssert.True(vm.HasGeneralFavourites);

            vm.SelectFocusedAppsSectionCommand.Execute(null);

            // 1. Copy-on-create clones all presets & macros with fresh IDs and clears TargetWindowProcessName
            vm.CompleteCreateProfile("Once Human", new ProfileIconInfo(), null, false, null, copyFromGeneral: true);
            TestAssert.NotNull(vm.ActiveProfile);
            TestAssert.Equal(2, vm.Favourites.Count);
            TestAssert.Equal(1, vm.SavedMacros.Count);
            TestAssert.True(vm.Favourites[0].Id != macroFav.Id);
            TestAssert.True(vm.SavedMacros[0].Id != macro.Id);
            TestAssert.Equal(vm.SavedMacros[0].Id, vm.Favourites[0].MacroId);
            TestAssert.Equal("F7", vm.Favourites[0].CustomTriggerHotkey?.DisplayName);
            TestAssert.Null(vm.ActiveProfile!.Configuration.Focus.TargetWindowProcessName);
            // General remains untouched
            TestAssert.Equal(2, vm.GeneralFavouritesCount);

            // 2. Copy single preset into a fresh empty profile
            vm.CompleteCreateProfile("Empty Target", new ProfileIconInfo(), null, false, null, copyFromGeneral: false);
            TestAssert.Equal(0, vm.Favourites.Count);
            var copied = vm.TransferPresetsFromGeneral(new[] { "gen-fav-mouse" }, moveFromGeneral: false);
            TestAssert.Equal(1, copied);
            TestAssert.Equal(1, vm.Favourites.Count);
            TestAssert.Equal("GFN AFK", vm.Favourites[0].Name);
            TestAssert.Equal(2, vm.GeneralFavouritesCount);

            // 3. Move macro preset into target profile -> removes from General & prunes unreferenced macro
            var moved = vm.TransferPresetsFromGeneral(new[] { "gen-fav-macro" }, moveFromGeneral: true);
            TestAssert.Equal(1, moved);
            TestAssert.Equal(2, vm.Favourites.Count);
            TestAssert.Equal(1, vm.SavedMacros.Count);
            TestAssert.Equal(1, vm.GeneralFavouritesCount);

            // Verify persistence across reload
            var vm2 = CreateTestMainViewModel(store);
            TestAssert.Equal(1, vm2.GeneralFavouritesCount);
            TestAssert.Equal("GFN AFK", vm2.GetGeneralFavouritesSnapshot()[0].Name);
        }
        finally
        {
            if (System.IO.File.Exists(tempFile)) System.IO.File.Delete(tempFile);
        }
    }

    private static OnceMKBMacro.ViewModels.MainViewModel CreateTestMainViewModel(ISettingsStoreService store)
    {
        return new OnceMKBMacro.ViewModels.MainViewModel(
            System.Windows.Threading.Dispatcher.CurrentDispatcher,
            new NoOpSpam(),
            new NoOpMouseSpam(),
            new NoOpRecorder(),
            new NoOpPlayback(),
            new NoOpKbHook(),
            new NoOpMouseHook(),
            new NoOpFocus(),
            new NoOpSound(),
            store,
            new NoOpDetection(),
            new IconService(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"oncemkb_micons_{Guid.NewGuid():N}")),
            new ProfileManagerService(),
            new PresetShareService(),
            new ThemeService());
    }

    private sealed class NoOpSpam : ISpamEngineService
    {
        public event Action? StateChanged { add { } remove { } }
        public event Action<long>? PressCountChanged { add { } remove { } }
        public bool IsRunning => false;
        public bool IsPausedForFocus => false;
        public long PressCount => 0;
        public void Start(SpamConfig config) { }
        public void Stop(bool isEmergency = false) { }
        public void UpdateConfig(SpamConfig config) { }
        public void Dispose() { }
    }

    private sealed class NoOpMouseSpam : IMouseSpamEngineService
    {
        public event Action? StateChanged { add { } remove { } }
        public event Action<long>? ClickCountChanged { add { } remove { } }
        public bool IsRunning => false;
        public bool IsPausedForFocus => false;
        public long ClickCount => 0;
        public void Start(MouseSpamConfig config) { }
        public void Stop(bool isEmergency = false) { }
        public void UpdateConfig(MouseSpamConfig config) { }
        public void Dispose() { }
    }

    private sealed class NoOpRecorder : IMacroRecorderService
    {
        public event Action? StateChanged { add { } remove { } }
        public event Action<int, long>? ProgressChanged { add { } remove { } }
        public bool IsRecording => false;
        public bool IsPaused => false;
        public int RecordedEventCount => 0;
        public void StartRecording() { }
        public void StartRecording(MacroRecordingOptions options) { }
        public void PauseRecording() { }
        public void ResumeRecording() { }
        public void RecordPhysicalKey(KeyBinding key, bool isKeyDown, long timestampTicks) { }
        public void RecordPhysicalMouse(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks) { }
        public void RecordPhysicalMouseMove(int x, int y, long timestampTicks) { }
        public void RecordPhysicalMouseWheel(int delta, bool isHorizontal, int x, int y, long timestampTicks) { }
        public IReadOnlyList<MacroEvent> StopRecording() => Array.Empty<MacroEvent>();
    }

    private sealed class NoOpPlayback : IMacroPlaybackService
    {
        public event Action? StateChanged { add { } remove { } }
        public event Action<int, int?>? IterationChanged { add { } remove { } }
        public bool IsPlaying => false;
        public bool IsPausedForFocus => false;
        public int CurrentIteration => 0;
        public int? TotalIterations => null;
        public void Start(MacroPlaybackConfig config) { }
        public void Stop(bool isEmergency = false) { }
        public void Dispose() { }
    }

    private sealed class NoOpKbHook : IGlobalKeyboardHookService
    {
        public event Action? TriggerPressed { add { } remove { } }
        public event Action? EmergencyStopPressed { add { } remove { } }
        public event Action? RecordTogglePressed { add { } remove { } }
        public event Action? RecordPausePressed { add { } remove { } }
        public event Action<KeyBinding>? CustomHotkeyPressed { add { } remove { } }
        public event Action<KeyBinding, bool, long>? PhysicalKeyEvent { add { } remove { } }
        public void Install() { }
        public void UpdateHotkeys(KeyBinding triggerHotkey, KeyBinding emergencyStopHotkey) { }
        public void UpdateRecordingHotkeys(KeyBinding? recordToggleHotkey, KeyBinding? recordPauseHotkey) { }
        public void UpdateCustomHotkeys(IEnumerable<KeyBinding> customHotkeys) { }
        public void StartCapture(Action<KeyBinding> onCaptured) { }
        public void CancelCapture() { }
        public void SetRecordingActive(bool isRecording) { }
        public void Dispose() { }
    }

    private sealed class NoOpMouseHook : IGlobalMouseHookService
    {
        public event Action<MouseButtonKind, bool, int, int, long>? PhysicalMouseEvent { add { } remove { } }
        public event Action<int, int, long>? PhysicalMouseMoveEvent { add { } remove { } }
        public event Action<int, bool, int, int, long>? PhysicalMouseWheelEvent { add { } remove { } }
        public void SetRecordingActive(bool isRecording) { }
        public void SetTrackMouseMove(bool trackMove) { }
        public void StartPositionPick(Action<int, int> onPicked) { }
        public void CancelPositionPick() { }
        public void Dispose() { }
    }

    private sealed class NoOpFocus : IWindowFocusService
    {
        public IReadOnlyList<WindowInfo> GetOpenWindows() => Array.Empty<WindowInfo>();
        public bool IsTargetWindowFocused(WindowInfo? target) => true;
        public WindowBounds? GetWindowBounds(WindowInfo? target) => null;
        public WindowBounds? GetForegroundWindowBounds(out string? processName) { processName = null; return null; }
    }

    private sealed class NoOpSound : ISoundFeedbackService
    {
        public void PlayStartCue() { }
        public void PlayStopCue() { }
        public void PlayEmergencyStopCue() { }
    }

    private sealed class NoOpDetection : IApplicationDetectionService
    {
        public event Action<DetectedAppInfo?>? ForegroundAppChanged { add { } remove { } }
        public DetectedAppInfo? CurrentExternalApp => null;
        public void Start() { }
        public void Stop() { }
        public DetectedAppInfo? RefreshNow() => null;
        public IReadOnlyList<DetectedAppInfo> GetRunningApplications() => Array.Empty<DetectedAppInfo>();
        public void Dispose() { }
    }
}
