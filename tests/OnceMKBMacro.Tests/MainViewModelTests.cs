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
        public int RecordedEventCount => 0;
        public void StartRecording() { IsRecording = true; StateChanged?.Invoke(); ProgressChanged?.Invoke(0, 0); }
        public void RecordPhysicalKey(KeyBinding key, bool isKeyDown, long timestampTicks) { }
        public void RecordPhysicalMouse(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks) { }
        public IReadOnlyList<MacroEvent> StopRecording() { IsRecording = false; StateChanged?.Invoke(); return Array.Empty<MacroEvent>(); }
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
        public event Action? TriggerPressed { add { } remove { } }
        public event Action? EmergencyStopPressed { add { } remove { } }
        public event Action<KeyBinding, bool, long>? PhysicalKeyEvent { add { } remove { } }
        public void Install() { }
        public void UpdateHotkeys(KeyBinding triggerHotkey, KeyBinding emergencyStopHotkey) { }
        public void StartCapture(Action<KeyBinding> onCaptured) { }
        public void CancelCapture() { }
        public void SetRecordingActive(bool isRecording) { }
        public void Dispose() { }
    }

    private sealed class DummyMouseHook : IGlobalMouseHookService
    {
        public event Action<MouseButtonKind, bool, int, int, long>? PhysicalMouseEvent { add { } remove { } }
        public void SetRecordingActive(bool isRecording) { }
        public void StartPositionPick(Action<int, int> onPicked) { }
        public void CancelPositionPick() { }
        public void Dispose() { }
    }

    private sealed class DummyWindowFocus : IWindowFocusService
    {
        public IReadOnlyList<WindowInfo> GetOpenWindows() => Array.Empty<WindowInfo>();
        public bool IsTargetWindowFocused(WindowInfo? target) => true;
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
}
