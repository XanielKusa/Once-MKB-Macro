using System.IO;
using System.Windows.Threading;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro.Tests;

public class MainViewModelTests
{
    private sealed class DummySpamEngine : ISpamEngineService
    {
        public event Action? StateChanged;
        public event Action<long>? PressCountChanged;
        public bool IsRunning { get; private set; }
        public bool IsPausedForFocus => false;
        public long PressCount => 0;
        public void Start(SpamConfig config) { IsRunning = true; StateChanged?.Invoke(); PressCountChanged?.Invoke(0); }
        public void Stop(bool isEmergency = false) { IsRunning = false; StateChanged?.Invoke(); }
        public void UpdateConfig(SpamConfig config) { }
        public void Dispose() { }
    }

    private sealed class DummyMouseSpamEngine : IMouseSpamEngineService
    {
        public event Action? StateChanged;
        public event Action<long>? ClickCountChanged;
        public bool IsRunning { get; private set; }
        public bool IsPausedForFocus => false;
        public long ClickCount => 0;
        public void Start(MouseSpamConfig config) { IsRunning = true; StateChanged?.Invoke(); ClickCountChanged?.Invoke(0); }
        public void Stop(bool isEmergency = false) { IsRunning = false; StateChanged?.Invoke(); }
        public void UpdateConfig(MouseSpamConfig config) { }
        public void Dispose() { }
    }

    private sealed class DummyMacroRecorder : IMacroRecorderService
    {
        public event Action? StateChanged;
        public event Action<int, long>? ProgressChanged;
        public bool IsRecording { get; private set; }
        public bool IsPaused { get; private set; }
        public int RecordedEventCount => 0;
        public void StartRecording() => StartRecording(new MacroRecordingOptions());
        public void StartRecording(MacroRecordingOptions options) { IsRecording = true; IsPaused = false; StateChanged?.Invoke(); ProgressChanged?.Invoke(0, 0); }
        public void PauseRecording() { if (IsRecording) { IsPaused = true; StateChanged?.Invoke(); } }
        public void ResumeRecording() { if (IsRecording) { IsPaused = false; StateChanged?.Invoke(); } }
        public void RecordPhysicalKey(KeyBinding key, bool isKeyDown, long timestampTicks) { }
        public void RecordPhysicalMouse(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks) { }
        public void RecordPhysicalMouseMove(int x, int y, long timestampTicks) { }
        public void RecordPhysicalMouseWheel(int delta, bool isHorizontal, int x, int y, long timestampTicks) { }
        public IReadOnlyList<MacroEvent> StopRecording() { IsRecording = false; IsPaused = false; StateChanged?.Invoke(); return Array.Empty<MacroEvent>(); }
    }

    private sealed class DummyMacroPlayback : IMacroPlaybackService
    {
        public event Action? StateChanged;
        public event Action<int, int?>? IterationChanged;
        public bool IsPlaying { get; private set; }
        public bool IsPausedForFocus => false;
        public int CurrentIteration => 0;
        public int? TotalIterations => null;
        public void Start(MacroPlaybackConfig config) { IsPlaying = true; StateChanged?.Invoke(); IterationChanged?.Invoke(1, 1); }
        public void Stop(bool isEmergency = false) { IsPlaying = false; StateChanged?.Invoke(); }
        public void Dispose() { }
    }

    private sealed class DummyKeyboardHook : IGlobalKeyboardHookService
    {
        private Action<KeyBinding>? _captureCallback;
        public event Action? TriggerPressed;
        public event Action? EmergencyStopPressed;
        public event Action? RecordTogglePressed;
        public event Action? RecordPausePressed;
        public event Action<KeyBinding>? CustomHotkeyPressed;
        public event Action<KeyBinding, bool, long>? PhysicalKeyEvent { add { } remove { } }
        public List<KeyBinding> RegisteredCustomHotkeys { get; } = new();
        public void Install() { }
        public void UpdateHotkeys(KeyBinding triggerHotkey, KeyBinding emergencyStopHotkey) { }
        public void UpdateRecordingHotkeys(KeyBinding? recordToggleHotkey, KeyBinding? recordPauseHotkey) { }
        public void UpdateCustomHotkeys(IEnumerable<KeyBinding> customHotkeys)
        {
            RegisteredCustomHotkeys.Clear();
            RegisteredCustomHotkeys.AddRange(customHotkeys);
        }
        public void StartCapture(Action<KeyBinding> onCaptured) { _captureCallback = onCaptured; }
        public void CancelCapture() { _captureCallback = null; }
        public void SimulateCapture(KeyBinding key)
        {
            var cb = _captureCallback;
            _captureCallback = null;
            cb?.Invoke(key);
        }
        public void SimulateTrigger() => TriggerPressed?.Invoke();
        public void SimulateEmergencyStop() => EmergencyStopPressed?.Invoke();
        public void SimulateRecordToggle() => RecordTogglePressed?.Invoke();
        public void SimulateRecordPause() => RecordPausePressed?.Invoke();
        public void SimulateCustomHotkey(KeyBinding key) => CustomHotkeyPressed?.Invoke(key);
        public void SetRecordingActive(bool isRecording) { }
        public void Dispose() { }
    }

    private sealed class DummyMouseHook : IGlobalMouseHookService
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

    private sealed class DummyWindowFocus : IWindowFocusService
    {
        public IReadOnlyList<WindowInfo> GetOpenWindows() => Array.Empty<WindowInfo>();
        public bool IsTargetWindowFocused(WindowInfo? target) => true;
        public WindowBounds? GetWindowBounds(WindowInfo? target) => null;
        public WindowBounds? GetForegroundWindowBounds(out string? processName) { processName = null; return null; }
    }

    private sealed class DummySoundFeedback : ISoundFeedbackService
    {
        public void PlayStartCue() { }
        public void PlayStopCue() { }
        public void PlayEmergencyStopCue() { }
    }

    private sealed class FakeAppDetection : IApplicationDetectionService
    {
        public event Action<DetectedAppInfo?>? ForegroundAppChanged;
        public DetectedAppInfo? CurrentExternalApp { get; set; }
        public void Start() { }
        public void Stop() { }
        public DetectedAppInfo? RefreshNow() => CurrentExternalApp;
        public IReadOnlyList<DetectedAppInfo> GetRunningApplications()
            => CurrentExternalApp is null ? Array.Empty<DetectedAppInfo>() : new[] { CurrentExternalApp };
        public void SimulateFocus(DetectedAppInfo? app)
        {
            CurrentExternalApp = app;
            ForegroundAppChanged?.Invoke(app);
        }
        public void Dispose() { }
    }

    public void GeneralAndFocusedAppProfiles_StayIndependentAndPersistAcrossRestart()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_VM_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var store = new SettingsStoreService(settingsPath);
            var detection = new FakeAppDetection
            {
                CurrentExternalApp = new DetectedAppInfo(
                    new IntPtr(500), 5000, "firefox", "firefox.exe", null, "Firefox", "Game A — Mozilla Firefox", true)
            };

            MainViewModel CreateVm(IApplicationDetectionService det) => new(
                Dispatcher.CurrentDispatcher,
                new DummySpamEngine(),
                new DummyMouseSpamEngine(),
                new DummyMacroRecorder(),
                new DummyMacroPlayback(),
                new DummyKeyboardHook(),
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                det,
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService());

            using (var vm = CreateVm(detection))
            {
                // Startup must always open in General section.
                TestAssert.Equal(AppSection.General, vm.ActiveSection);
                vm.MillisecondsText = "111";

                vm.SelectFocusedAppsSectionCommand.Execute(null);
                TestAssert.Equal(AppSection.FocusedApps, vm.ActiveSection);

                vm.CompleteCreateProfile("Game Alpha", new ProfileIconInfo(), "Game A", true, null);
                vm.MillisecondsText = "222";

                vm.CompleteCreateProfile("Game Beta", new ProfileIconInfo(), "Game B", true, null);
                vm.MillisecondsText = "333";

                // Switch back to General and verify General was untouched.
                vm.SelectGeneralSectionCommand.Execute(null);
                TestAssert.Equal("111", vm.MillisecondsText);
            }

            // Simulate full app restart by loading from the same settings.json.
            var detectionRestart = new FakeAppDetection
            {
                CurrentExternalApp = new DetectedAppInfo(
                    new IntPtr(600), 6000, "firefox", "firefox.exe", null, "Firefox", "Game B — Mozilla Firefox", true)
            };

            using (var vm2 = CreateVm(detectionRestart))
            {
                TestAssert.Equal(AppSection.General, vm2.ActiveSection);
                TestAssert.Equal("111", vm2.MillisecondsText);

                vm2.SelectFocusedAppsSectionCommand.Execute(null);
                // Title rule "Game B" should automatically select Game Beta!
                TestAssert.NotNull(vm2.ActiveProfile);
                TestAssert.Equal("Game Beta", vm2.ActiveProfile!.Name);
                TestAssert.Equal("333", vm2.MillisecondsText);

                // Switch to Game Alpha in dropdown and verify its independent value.
                var alphaItem = vm2.AvailableProfiles.First(p => p.Profile.Name == "Game Alpha");
                vm2.SelectedProfileItem = alphaItem;
                TestAssert.Equal("222", vm2.MillisecondsText);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void RenameFavourites_SyncsMacroName_AndLoadFavouritePopulatesDetails()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Rename_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var keyF = new KeyBinding(0x46, 0x21, false, "F");
            var macro = new MacroDefinition
            {
                Id = "macro-r1",
                Name = "Original Macro",
                Events = new List<MacroEvent>
                {
                    new(keyF, MacroKeyAction.Down, 0),
                    new(keyF, MacroKeyAction.Up, 55)
                }
            };

            var store = new SettingsStoreService(settingsPath);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Macro.Macros.Add(macro);
            general.Favourites.Add(FavouritePresetHelper.CreateSpamPresetFavourite(
                "Old KB", keyF, 0, 0, 100, false, 0, false, null));
            general.Favourites.Add(FavouritePresetHelper.CreateMousePresetFavourite(
                "Old Mouse", MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 0, 0, 100, false, 0, false, null));
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            using (var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                new DummySpamEngine(),
                new DummyMouseSpamEngine(),
                new DummyMacroRecorder(),
                new DummyMacroPlayback(),
                new DummyKeyboardHook(),
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService()))
            {
                // Unlisted saved macro must be surfaced automatically in Favourites.
                var macroFav = vm.Favourites.FirstOrDefault(f => f.Kind == FavouriteKind.Macro && f.MacroId == macro.Id);
                TestAssert.NotNull(macroFav);

                var kbFav = vm.Favourites.First(f => f.Kind == FavouriteKind.SpamPreset);
                var mouseFav = vm.Favourites.First(f => f.Kind == FavouriteKind.MousePreset);

                // Rename all three kinds uniformly.
                vm.CompleteRenameFavourite(kbFav, "New KB");
                vm.CompleteRenameFavourite(mouseFav, "New Mouse");
                vm.CompleteRenameFavourite(macroFav!, "New Macro");

                TestAssert.Equal("New KB", kbFav.Name);
                TestAssert.Equal("New Mouse", mouseFav.Name);
                TestAssert.Equal("New Macro", macroFav!.Name);
                TestAssert.Equal("New Macro", vm.SavedMacros[0].Name);

                // Click/load each and verify SelectedPresetDetails updates.
                vm.LoadFavouriteCommand.Execute(kbFav);
                TestAssert.NotNull(vm.SelectedPresetDetails);
                TestAssert.Equal("KEYBOARD", vm.SelectedPresetDetails!.KindBadge);
                TestAssert.Equal("F", vm.SelectedPresetDetails.PrimaryButtonLabel);
                TestAssert.True(kbFav.IsSelected);

                vm.LoadFavouriteCommand.Execute(mouseFav);
                TestAssert.Equal("MOUSE", vm.SelectedPresetDetails!.KindBadge);
                TestAssert.Equal("Left Click", vm.SelectedPresetDetails.PrimaryButtonLabel);
                TestAssert.False(kbFav.IsSelected);
                TestAssert.True(mouseFav.IsSelected);

                vm.LoadFavouriteCommand.Execute(macroFav);
                TestAssert.Equal("MACRO", vm.SelectedPresetDetails!.KindBadge);
                TestAssert.Equal(1, vm.SelectedPresetDetails.Steps.Count);
                TestAssert.Equal(55L, vm.SelectedPresetDetails.Steps[0].HoldDurationMs);

                // Deleting the sole macro favourite removes its underlying macro cleanly.
                vm.DeleteFavouriteCommand.Execute(macroFav);
                TestAssert.Empty(vm.SavedMacros);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void EditSavedMacro_AndRecordingLifecycleEvents_WorkCleanly()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_EditMacro_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var keyF = new KeyBinding(0x46, 0x21, false, "F");
            var keyE = new KeyBinding(0x45, 0x12, false, "E");
            var macro = new MacroDefinition
            {
                Id = "macro-edit-1",
                Name = "Editable Macro",
                Events = new List<MacroEvent>
                {
                    new(keyF, MacroKeyAction.Down, 0),
                    new(keyF, MacroKeyAction.Up, 50),
                    new(keyF, MacroKeyAction.Down, 200),
                    new(keyF, MacroKeyAction.Up, 50)
                }
            };

            var store = new SettingsStoreService(settingsPath);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Macro.Macros.Add(macro);
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            var startedFired = 0;
            var stoppedFired = 0;

            using (var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                new DummySpamEngine(),
                new DummyMouseSpamEngine(),
                new DummyMacroRecorder(),
                new DummyMacroPlayback(),
                new DummyKeyboardHook(),
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService()))
            {
                vm.RecordingStarted += () => startedFired++;
                vm.RecordingStopped += () => stoppedFired++;

                vm.ToggleRecordCommand.Execute(null);
                TestAssert.Equal(1, startedFired);
                TestAssert.Equal(0, stoppedFired);

                vm.ToggleRecordCommand.Execute(null);
                TestAssert.Equal(1, startedFired);
                TestAssert.Equal(1, stoppedFired);

                var editedEvents = new List<MacroEvent>
                {
                    new(keyE, MacroKeyAction.Down, 0),
                    new(keyE, MacroKeyAction.Up, 50),
                    new(keyE, MacroKeyAction.Down, 1500),
                    new(keyE, MacroKeyAction.Up, 50)
                };

                var liveMacro = vm.SavedMacros[0];
                var linkedFav = vm.Favourites.First(f => f.Kind == FavouriteKind.Macro && f.MacroId == liveMacro.Id);

                vm.LoadFavouriteCommand.Execute(linkedFav);
                vm.CompleteEditSavedMacro(liveMacro, editedEvents);

                TestAssert.Equal(1600L, liveMacro.TotalDurationMs);
                TestAssert.Equal(liveMacro.Summary, linkedFav.MacroSummary);
                TestAssert.Equal("E", vm.SelectedPresetDetails!.Steps[0].InputLabel);
                TestAssert.Equal(1500L, vm.SelectedPresetDetails.Steps[1].GapBeforeMs);
            }

            // Verify persisted edited events survived restart.
            var reloaded = store.Load();
            TestAssert.Equal("E", reloaded.General!.Macro.Macros[0].Events[0].Key!.DisplayName);
            TestAssert.Equal(1500L, reloaded.General.Macro.Macros[0].Events[2].DelayFromPreviousMs);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void FavouriteFilterView_DefaultsToAllAndFiltersByKind()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Filter_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var keyF = new KeyBinding(0x46, 0x21, false, "F");
            var keyG = new KeyBinding(0x47, 0x22, false, "G");
            var macro = new MacroDefinition
            {
                Id = "macro-filter-1",
                Name = "Test Macro",
                Events = new List<MacroEvent>
                {
                    new(keyF, MacroKeyAction.Down, 0),
                    new(keyF, MacroKeyAction.Up, 40)
                }
            };

            var store = new SettingsStoreService(settingsPath);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Macro.Macros.Add(macro);
            general.Favourites.Add(FavouritePresetHelper.CreateKeyFavourite("Key G", keyG));
            general.Favourites.Add(FavouritePresetHelper.CreateSpamPresetFavourite("KB F", keyF, 0, 0, 100, false, 0, false, null));
            general.Favourites.Add(FavouritePresetHelper.CreateMousePresetFavourite("Mouse L", MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 0, 0, 100, false, 0, false, null));
            general.Favourites.Add(FavouritePresetHelper.CreateMacroFavourite("Macro 1", macro, MacroPlaybackMode.Once, 1));
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            using var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                new DummySpamEngine(),
                new DummyMouseSpamEngine(),
                new DummyMacroRecorder(),
                new DummyMacroPlayback(),
                new DummyKeyboardHook(),
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService());

            TestAssert.Equal(FavouriteFilterKind.All, vm.ActiveFavouriteFilter);
            TestAssert.True(vm.IsFilterAll);
            TestAssert.Equal(4, vm.FilteredFavourites.Count);

            vm.FilterKeyboardFavouritesCommand.Execute(null);
            TestAssert.True(vm.IsFilterKeyboard);
            TestAssert.Equal(2, vm.FilteredFavourites.Count);

            vm.FilterMouseFavouritesCommand.Execute(null);
            TestAssert.True(vm.IsFilterMouse);
            TestAssert.Equal(1, vm.FilteredFavourites.Count);
            TestAssert.Equal("Mouse L", vm.FilteredFavourites[0].Name);

            vm.FilterMacroFavouritesCommand.Execute(null);
            TestAssert.True(vm.IsFilterMacro);
            TestAssert.Equal(1, vm.FilteredFavourites.Count);
            TestAssert.Equal("Macro 1", vm.FilteredFavourites[0].Name);

            vm.FilterAllFavouritesCommand.Execute(null);
            TestAssert.True(vm.IsFilterAll);
            TestAssert.Equal(4, vm.FilteredFavourites.Count);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void MultiActiveAndPerPresetHotkeys_RunMultiplePresetsConcurrentlyAndStopOnEmergency()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_Multi_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var keyF = new KeyBinding(0x46, 0x21, false, "F");
            var keyG = new KeyBinding(0x47, 0x22, false, "G");
            var keyF7 = new KeyBinding(0x76, 0x41, false, "F7");
            var keyF9 = new KeyBinding(0x78, 0x43, false, "F9");
            var macro = new MacroDefinition
            {
                Id = "macro-multi-1",
                Name = "Multi Macro",
                Events = new List<MacroEvent>
                {
                    new(keyG, MacroKeyAction.Down, 0),
                    new(keyG, MacroKeyAction.Up, 40)
                }
            };

            var store = new SettingsStoreService(settingsPath);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Macro.Macros.Add(macro);
            general.Favourites.Add(FavouritePresetHelper.CreateSpamPresetFavourite(
                "KB Spam", keyF, 0, 0, 100, false, 0, false, null, holdKey: false, customTriggerHotkey: keyF7));
            general.Favourites.Add(FavouritePresetHelper.CreateMousePresetFavourite(
                "Mouse Click", MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 0, 0, 100, false, 0, false, null, customTriggerHotkey: keyF9));
            general.Favourites.Add(FavouritePresetHelper.CreateMacroFavourite(
                "Macro Run", macro, MacroPlaybackMode.LoopUntilStopped, 1, customTriggerHotkey: null));
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            var kbEngine = new DummySpamEngine();
            var mouseEngine = new DummyMouseSpamEngine();
            var macroEngine = new DummyMacroPlayback();
            var hook = new DummyKeyboardHook();

            using var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                kbEngine,
                mouseEngine,
                new DummyMacroRecorder(),
                macroEngine,
                hook,
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService());

            var kbFav = vm.Favourites.First(f => f.Kind == FavouriteKind.SpamPreset);
            var mouseFav = vm.Favourites.First(f => f.Kind == FavouriteKind.MousePreset);
            var macroFav = vm.Favourites.First(f => f.Kind == FavouriteKind.Macro);

            TestAssert.Equal("F7", kbFav.TriggerBadgeText);
            TestAssert.Equal("F9", mouseFav.TriggerBadgeText);
            TestAssert.Equal("F6", macroFav.TriggerBadgeText);

            // Enable Multi-Active and activate all three presets (macroFav may already be auto-selected on startup).
            vm.ToggleMultiSelectCommand.Execute(null);
            TestAssert.True(vm.IsMultiSelectActive);

            vm.LoadFavouriteCommand.Execute(kbFav);
            vm.LoadFavouriteCommand.Execute(mouseFav);
            if (!macroFav.IsSelected)
            {
                vm.LoadFavouriteCommand.Execute(macroFav);
            }

            TestAssert.True(kbFav.IsSelected);
            TestAssert.True(mouseFav.IsSelected);
            TestAssert.True(macroFav.IsSelected);
            TestAssert.Equal(3, vm.ActiveFavouritesCount);
            TestAssert.True(hook.RegisteredCustomHotkeys.Any(k => k.MatchesPhysicalKey(keyF7)));
            TestAssert.True(hook.RegisteredCustomHotkeys.Any(k => k.MatchesPhysicalKey(keyF9)));

            // Trigger each preset independently and concurrently.
            hook.SimulateCustomHotkey(keyF7);
            TestAssert.True(kbEngine.IsRunning);
            TestAssert.True(kbFav.IsRunning);
            TestAssert.False(mouseEngine.IsRunning);
            TestAssert.False(macroEngine.IsPlaying);

            hook.SimulateCustomHotkey(keyF9);
            TestAssert.True(kbEngine.IsRunning);
            TestAssert.True(mouseEngine.IsRunning);
            TestAssert.True(mouseFav.IsRunning);
            TestAssert.False(macroEngine.IsPlaying);

            hook.SimulateTrigger(); // Default F6 starts the macro preset.
            TestAssert.True(kbEngine.IsRunning);
            TestAssert.True(mouseEngine.IsRunning);
            TestAssert.True(macroEngine.IsPlaying);
            TestAssert.True(macroFav.IsRunning);

            // Pressing F9 again toggles only the Mouse preset off.
            hook.SimulateCustomHotkey(keyF9);
            TestAssert.True(kbEngine.IsRunning);
            TestAssert.False(mouseEngine.IsRunning);
            TestAssert.False(mouseFav.IsRunning);
            TestAssert.True(macroEngine.IsPlaying);

            // Global Emergency Stop stops everything.
            hook.SimulateEmergencyStop();
            TestAssert.False(kbEngine.IsRunning);
            TestAssert.False(mouseEngine.IsRunning);
            TestAssert.False(macroEngine.IsPlaying);
            TestAssert.False(kbFav.IsRunning);
            TestAssert.False(mouseFav.IsRunning);
            TestAssert.False(macroFav.IsRunning);

            // Turning Multi-Active off collapses selection to one preset.
            vm.ToggleMultiSelectCommand.Execute(null);
            TestAssert.False(vm.IsMultiSelectActive);
            TestAssert.Equal(1, vm.ActiveFavouritesCount);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void PerPresetHotkey_RejectsEmergencyStopAndTargetKeyConflicts_AndPersistsAcrossRestart()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_PresetKey_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var keyF = new KeyBinding(0x46, 0x21, false, "F");
            var keyF7 = new KeyBinding(0x76, 0x41, false, "F7");
            var keyF8 = new KeyBinding(0x77, 0x42, false, "F8");

            // Validator checks.
            var emergConflict = KeyConflictValidator.ValidatePresetTrigger(keyF8, keyF, keyF8);
            TestAssert.False(emergConflict.IsValid);

            var targetConflict = KeyConflictValidator.ValidatePresetTrigger(keyF, keyF, keyF8);
            TestAssert.False(targetConflict.IsValid);

            var validCustom = KeyConflictValidator.ValidatePresetTrigger(keyF7, keyF, keyF8);
            TestAssert.True(validCustom.IsValid);

            var store = new SettingsStoreService(settingsPath);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Favourites.Add(FavouritePresetHelper.CreateSpamPresetFavourite(
                "KB F", keyF, 0, 0, 100, false, 0, false, null));
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            var hook = new DummyKeyboardHook();
            using (var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                new DummySpamEngine(),
                new DummyMouseSpamEngine(),
                new DummyMacroRecorder(),
                new DummyMacroPlayback(),
                hook,
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService()))
            {
                var kbFav = vm.Favourites[0];
                vm.LoadFavouriteCommand.Execute(kbFav);

                // Attempt to bind global emergency stop (F8) -> rejected.
                vm.StartCapturePresetTriggerCommand.Execute(null);
                hook.SimulateCapture(keyF8);
                TestAssert.True(vm.HasValidationMessage);
                TestAssert.Null(kbFav.CustomTriggerHotkey);

                // Attempt to bind target key (F) -> rejected.
                vm.StartCapturePresetTriggerCommand.Execute(null);
                hook.SimulateCapture(keyF);
                TestAssert.True(vm.HasValidationMessage);
                TestAssert.Null(kbFav.CustomTriggerHotkey);

                // Bind valid key (F7) -> accepted and updated on badge + details.
                vm.StartCapturePresetTriggerCommand.Execute(null);
                hook.SimulateCapture(keyF7);
                TestAssert.False(vm.HasValidationMessage);
                TestAssert.NotNull(kbFav.CustomTriggerHotkey);
                TestAssert.Equal("F7", kbFav.CustomTriggerHotkey!.DisplayName);
                TestAssert.Equal("F7", kbFav.TriggerBadgeText);
            }

            // Reload from disk and verify custom trigger persisted.
            var reloaded = store.Load();
            TestAssert.NotNull(reloaded.General!.Favourites[0].CustomTriggerHotkey);
            TestAssert.Equal("F7", reloaded.General.Favourites[0].CustomTriggerHotkey!.DisplayName);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void RecordingHotkeysPauseResumeAndPlaybackSpeed_WorkAndPersist()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_RecUx_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var store = new SettingsStoreService(settingsPath);
            var hook = new DummyKeyboardHook();

            using (var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                new DummySpamEngine(),
                new DummyMouseSpamEngine(),
                new DummyMacroRecorder(),
                new DummyMacroPlayback(),
                hook,
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService()))
            {
                hook.SimulateRecordToggle();
                TestAssert.True(vm.IsRecording);
                TestAssert.False(vm.IsRecordingPaused);

                hook.SimulateRecordPause();
                TestAssert.True(vm.IsRecordingPaused);
                TestAssert.Equal("PAUSED", vm.StatusLabel);

                hook.SimulateRecordPause();
                TestAssert.False(vm.IsRecordingPaused);

                hook.SimulateRecordToggle();
                TestAssert.False(vm.IsRecording);

                vm.SetPlaybackSpeedCommand.Execute("2");
                TestAssert.Equal(2.0, vm.MacroPlaybackSpeed);
                TestAssert.True(vm.IsSpeedDouble);
                vm.MouseRecordMode = MouseRecordMode.ExactPath;
                vm.MacroCoordinateMode = MacroCoordinateMode.WindowRelative;
            }

            var reloaded = store.Load();
            TestAssert.Equal(2.0, reloaded.General!.Macro.LastMacroPlaybackSpeed);
            TestAssert.Equal(MouseRecordMode.ExactPath, reloaded.General.Macro.MouseRecordMode);
            TestAssert.Equal(MacroCoordinateMode.WindowRelative, reloaded.General.Macro.MacroCoordinateMode);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void MultiActiveSameHotkey_RunsTwoMouseAndOneKeyboardSimultaneouslyAndTogglesOffTogether()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_SameF6_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var keySpace = new KeyBinding(0x20, 0x39, false, "Space");

            var store = new SettingsStoreService(settingsPath);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Favourites.Add(FavouritePresetHelper.CreateMousePresetFavourite(
                "OH - LMB", MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 0, 0, 50, true, 10, false, null));
            general.Favourites.Add(FavouritePresetHelper.CreateMousePresetFavourite(
                "OH - Hold RMB", MouseButtonKind.Right, MouseClickType.Hold, false, 0, 0, 0, 0, 100, false, 0, false, null));
            general.Favourites.Add(FavouritePresetHelper.CreateSpamPresetFavourite(
                "OH - Jump", keySpace, 0, 0, 100, true, 15, false, null));
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            var kbInstances = new List<DummySpamEngine>();
            var mouseInstances = new List<DummyMouseSpamEngine>();

            DummySpamEngine MakeKb()
            {
                var e = new DummySpamEngine();
                kbInstances.Add(e);
                return e;
            }

            DummyMouseSpamEngine MakeMouse()
            {
                var e = new DummyMouseSpamEngine();
                mouseInstances.Add(e);
                return e;
            }

            var hook = new DummyKeyboardHook();

            using var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                MakeKb(),
                MakeMouse(),
                new DummyMacroRecorder(),
                new DummyMacroPlayback(),
                hook,
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService(),
                spamEngineFactory: MakeKb,
                mouseSpamEngineFactory: MakeMouse);

            vm.ToggleMultiSelectCommand.Execute(null);
            foreach (var fav in vm.Favourites)
            {
                if (!fav.IsSelected)
                {
                    vm.LoadFavouriteCommand.Execute(fav);
                }
            }

            TestAssert.Equal(3, vm.ActiveFavouritesCount);
            TestAssert.Equal("Start All (3)", vm.ToggleButtonText);

            // Press F6 once -> all 3 start simultaneously using distinct engine instances.
            hook.SimulateTrigger();

            TestAssert.True(vm.IsRunning);
            TestAssert.Equal(2, mouseInstances.Count);
            TestAssert.Equal(1, kbInstances.Count);
            TestAssert.True(mouseInstances.All(e => e.IsRunning));
            TestAssert.True(kbInstances.All(e => e.IsRunning));
            TestAssert.True(vm.Favourites.All(f => f.IsRunning));
            TestAssert.Equal("3 active presets", vm.ActivityCounterLabel);
            TestAssert.Equal("Stop All (F6)", vm.ToggleButtonText);

            // Press F6 again -> all 3 stop cleanly together.
            hook.SimulateTrigger();

            TestAssert.False(vm.IsRunning);
            TestAssert.True(mouseInstances.All(e => !e.IsRunning));
            TestAssert.True(kbInstances.All(e => !e.IsRunning));
            TestAssert.True(vm.Favourites.All(f => !f.IsRunning));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void MultiActiveOverlap_BlocksSelectionAndAppliesKeepExistingKeepIncomingKeepNoneAndCancel()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_OverlapSel_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var store = new SettingsStoreService(settingsPath);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Favourites.Add(FavouritePresetHelper.CreateMousePresetFavourite(
                "LMB Spam", MouseButtonKind.Left, MouseClickType.Single, false, 0, 0, 0, 0, 50, false, 0, false, null));
            general.Favourites.Add(FavouritePresetHelper.CreateMousePresetFavourite(
                "LMB Hold", MouseButtonKind.Left, MouseClickType.Hold, false, 0, 0, 0, 0, 100, false, 0, false, null));
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            using var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                new DummySpamEngine(),
                new DummyMouseSpamEngine(),
                new DummyMacroRecorder(),
                new DummyMacroPlayback(),
                new DummyKeyboardHook(),
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService());

            var lmbSpam = vm.Favourites.First(f => f.Name == "LMB Spam");
            var lmbHold = vm.Favourites.First(f => f.Name == "LMB Hold");

            vm.ToggleMultiSelectCommand.Execute(null);
            vm.LoadFavouriteCommand.Execute(lmbSpam);
            TestAssert.True(lmbSpam.IsSelected);

            // 1. Cancel (null) -> blocked, existing remains selected, validation message shown.
            vm.ResolvePresetOverlapRequested = _ => null;
            vm.LoadFavouriteCommand.Execute(lmbHold);
            TestAssert.True(lmbSpam.IsSelected);
            TestAssert.False(lmbHold.IsSelected);
            TestAssert.True(vm.HasValidationMessage);

            // 2. KeepExisting -> existing stays, incoming stays unselected.
            vm.ResolvePresetOverlapRequested = _ => PresetOverlapChoice.KeepExisting;
            vm.LoadFavouriteCommand.Execute(lmbHold);
            TestAssert.True(lmbSpam.IsSelected);
            TestAssert.False(lmbHold.IsSelected);
            TestAssert.False(vm.HasValidationMessage);

            // 3. KeepIncoming -> existing deselected, incoming selected.
            vm.ResolvePresetOverlapRequested = _ => PresetOverlapChoice.KeepIncoming;
            vm.LoadFavouriteCommand.Execute(lmbHold);
            TestAssert.False(lmbSpam.IsSelected);
            TestAssert.True(lmbHold.IsSelected);

            // 4. KeepNone -> both deselected.
            vm.ResolvePresetOverlapRequested = _ => PresetOverlapChoice.KeepNone;
            vm.LoadFavouriteCommand.Execute(lmbSpam);
            TestAssert.False(lmbSpam.IsSelected);
            TestAssert.False(lmbHold.IsSelected);
            TestAssert.Equal(0, vm.ActiveFavouritesCount);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    public void RuntimeOverlapOnHotkeyAndMacroEdit_BlocksExecutionAndResolvesCleanly()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"OnceMKBMacro_RuntimeOverlap_{Guid.NewGuid():N}");
        var settingsPath = Path.Combine(tempDir, "settings.json");
        var iconDir = Path.Combine(tempDir, "icons");

        try
        {
            var keyF = new KeyBinding(0x46, 0x21, false, "F");
            var keySpace = new KeyBinding(0x20, 0x39, false, "Space");
            var keyF7 = new KeyBinding(0x76, 0x41, false, "F7");
            var macro = new MacroDefinition
            {
                Id = "macro-edit-ov",
                Name = "Editable",
                Events = new List<MacroEvent>
                {
                    new(keyF, MacroKeyAction.Down, 0),
                    new(keyF, MacroKeyAction.Up, 40)
                }
            };

            var store = new SettingsStoreService(settingsPath);
            var settings = AppSettings.CreateDefault();
            var general = PresetConfiguration.CreateDefault();
            general.Macro.Macros.Add(macro);
            general.Favourites.Add(FavouritePresetHelper.CreateSpamPresetFavourite(
                "Jump", keySpace, 0, 0, 100, false, 0, false, null, customTriggerHotkey: keyF7));
            general.Favourites.Add(FavouritePresetHelper.CreateMacroFavourite(
                "Editable", macro, MacroPlaybackMode.LoopUntilStopped, 1, customTriggerHotkey: null));
            settings.ApplyGeneralConfiguration(general);
            store.Save(settings);

            var hook = new DummyKeyboardHook();
            var kbEngine = new DummySpamEngine();
            var macroEngine = new DummyMacroPlayback();

            using var vm = new MainViewModel(
                Dispatcher.CurrentDispatcher,
                kbEngine,
                new DummyMouseSpamEngine(),
                new DummyMacroRecorder(),
                macroEngine,
                hook,
                new DummyMouseHook(),
                new DummyWindowFocus(),
                new DummySoundFeedback(),
                store,
                new FakeAppDetection(),
                new IconService(iconDir),
                new ProfileManagerService(),
                new PresetShareService());

            var jumpFav = vm.Favourites.First(f => f.Name == "Jump");
            var macroFav = vm.Favourites.First(f => f.Name == "Editable");

            vm.ToggleMultiSelectCommand.Execute(null);
            if (!jumpFav.IsSelected) vm.LoadFavouriteCommand.Execute(jumpFav);
            if (!macroFav.IsSelected) vm.LoadFavouriteCommand.Execute(macroFav);

            // Start Jump on F7.
            hook.SimulateCustomHotkey(keyF7);
            TestAssert.True(kbEngine.IsRunning);

            // Edit macro to now include Space -> conflicts with Jump.
            PresetOverlapConflict? seenConflict = null;
            vm.ResolvePresetOverlapRequested = conflict =>
            {
                seenConflict = conflict;
                return PresetOverlapChoice.KeepExisting; // Keep Jump, deselect macro.
            };

            var liveMacro = vm.SavedMacros[0];
            vm.CompleteEditSavedMacro(liveMacro, new List<MacroEvent>
            {
                new(keySpace, MacroKeyAction.Down, 0),
                new(keySpace, MacroKeyAction.Up, 40)
            });

            TestAssert.NotNull(seenConflict);
            TestAssert.Contains(seenConflict!.OverlappingInputLabels, l => l == "Space");
            TestAssert.False(macroFav.IsSelected);
            TestAssert.True(jumpFav.IsSelected);

            // Test runtime hotkey conflict block when both are forced selected.
            macroFav.IsSelected = true;
            hook.SimulateCustomHotkey(keyF7); // Start Jump through the VM so it is tracked as running.
            TestAssert.True(kbEngine.IsRunning);
            vm.ResolvePresetOverlapRequested = _ => null; // Block completely.
            hook.SimulateTrigger(); // Try to start macroFav on F6 -> blocked!
            TestAssert.False(macroEngine.IsPlaying);
            TestAssert.True(vm.HasValidationMessage);

            // Now resolve with KeepIncoming -> stops overlapping Jump and starts macro!
            vm.ResolvePresetOverlapRequested = _ => PresetOverlapChoice.KeepIncoming;
            hook.SimulateTrigger();
            TestAssert.True(macroEngine.IsPlaying);
            TestAssert.False(kbEngine.IsRunning);
            TestAssert.False(jumpFav.IsSelected);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
