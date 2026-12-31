using System.ComponentModel;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;
using OnceMKBMacro.ViewModels;
using WinForms = System.Windows.Forms;

namespace OnceMKBMacro;

public partial class MainWindow : Window
{
    private static readonly Regex DigitsOnlyRegex = new("^[0-9]+$", RegexOptions.Compiled);
    private static readonly Regex SignedDigitsRegex = new("^[0-9-]+$", RegexOptions.Compiled);
    private readonly MainViewModel _viewModel;
    private readonly IInputSenderService _inputSender;
    private readonly IGlobalKeyboardHookService _keyboardHook;
    private readonly SystemTrayService _trayService;
    private readonly IIconService _iconService;
    private readonly IProfileManagerService _profileManager;
    private readonly IOnlineGameSearchService _onlineSearchService;
    private readonly IOnlinePresetSuggestionService _onlineSuggestionService;
    private readonly IPresetShareService _presetShareService;
    private SettingsWindow? _settingsWindow;
    private RecordingBorderOverlayWindow? _recordingBorderOverlay;
    private RecordingControlBarWindow? _recordingControlBar;
    private bool _wasMinimizedForRecording;

    public MainWindow()
    {
        InitializeComponent();

        _inputSender = new InputSenderService();
        var windowFocus = new WindowFocusService();
        var soundFeedback = new SoundFeedbackService();
        var spamEngine = new SpamEngineService(_inputSender, windowFocus);
        var mouseSpamEngine = new MouseSpamEngineService(_inputSender, windowFocus);
        var macroRecorder = new MacroRecorderService();
        var macroPlayback = new MacroPlaybackService(_inputSender, windowFocus);
        var keyboardHook = new GlobalKeyboardHookService(Dispatcher);
        _keyboardHook = keyboardHook;
        var mouseHook = new GlobalMouseHookService(Dispatcher);
        var settingsStore = new SettingsStoreService();
        var appDetection = new ApplicationDetectionService(Dispatcher);
        _iconService = new IconService();
        _profileManager = new ProfileManagerService();
        _onlineSearchService = new OnlineGameSearchService();
        _onlineSuggestionService = new OnlinePresetSuggestionService();
        _presetShareService = new PresetShareService();

        _viewModel = new MainViewModel(
            Dispatcher,
            spamEngine,
            mouseSpamEngine,
            macroRecorder,
            macroPlayback,
            keyboardHook,
            mouseHook,
            windowFocus,
            soundFeedback,
            settingsStore,
            appDetection,
            _iconService,
            _profileManager,
            _presetShareService,
            spamEngineFactory: () => new SpamEngineService(_inputSender, windowFocus),
            mouseSpamEngineFactory: () => new MouseSpamEngineService(_inputSender, windowFocus),
            macroPlaybackFactory: () => new MacroPlaybackService(_inputSender, windowFocus),
            inputSender: _inputSender);

        DataContext = _viewModel;
        _viewModel.ResolvePresetOverlapRequested = OnResolvePresetOverlapRequested;

        _viewModel.OpenCreateProfileRequested += () => OpenProfileEditor(editExisting: false, startOnLinkTab: false);
        _viewModel.OpenLinkExistingProfileRequested += () => OpenProfileEditor(editExisting: false, startOnLinkTab: true);
        _viewModel.OpenEditProfileRequested += () => OpenProfileEditor(editExisting: true, startOnLinkTab: false);
        _viewModel.OpenManageProfilesRequested += OpenManageProfilesDialog;
        _viewModel.OpenImportFromGeneralRequested += OpenImportFromGeneralDialog;
        _viewModel.OpenOnlineSuggestionsRequested += OpenOnlineSuggestions;
        _viewModel.OpenImportCodeRequested += OpenImportPresetDialog;
        _viewModel.ShareCodeCopied += OnShareCodeCopied;
        _viewModel.EditFavouriteRequested += OnEditFavouriteRequested;
        _viewModel.RecordingStarted += OnRecordingStarted;
        _viewModel.RecordingStopped += OnRecordingStopped;
        _viewModel.RecordingOverlayStateChanged += OnRecordingOverlayStateChanged;
        _viewModel.EditSavedMacroRequested += OnEditSavedMacroRequested;
        _viewModel.EditDraftMacroRequested += OnEditDraftMacroRequested;

        _trayService = new SystemTrayService();
        _trayService.RestoreRequested += () => Dispatcher.BeginInvoke(RestoreFromTray);
        _trayService.ToggleStartStopRequested += () => Dispatcher.BeginInvoke(() => _viewModel.ToggleStartStopCommand.Execute(null));
        _trayService.EmergencyStopRequested += () => Dispatcher.BeginInvoke(() => _viewModel.EmergencyStopCommand.Execute(null));
        _trayService.ExitRequested += () => Dispatcher.BeginInvoke(Close);
        _trayService.UpdateStatus(_viewModel.StatusLabel, _viewModel.ToggleButtonText, _viewModel.EmergencyStopHotkeyDisplay);

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        StateChanged += OnWindowStateChanged;
        Closing += OnWindowClosing;
        Closed += (_, _) => Application.Current?.Shutdown();
        PreviewKeyDown += OnWindowPreviewKey;
        PreviewKeyUp += OnWindowPreviewKey;
        AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.StatusLabel)
            or nameof(MainViewModel.ToggleButtonText)
            or nameof(MainViewModel.EmergencyStopHotkeyDisplay))
        {
            _trayService.UpdateStatus(
                _viewModel.StatusLabel,
                _viewModel.ToggleButtonText,
                _viewModel.EmergencyStopHotkeyDisplay);
        }
    }

    private void OnWindowStateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Minimized && _viewModel.MinimizeToTray)
        {
            ShowInTaskbar = false;
            Hide();
        }
    }

    private void RestoreFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = WindowState.Normal;
        Activate();
        Focus();
    }

    private void OnWindowPreviewKey(object sender, KeyEventArgs e)
    {
        // Swallow WPF keyboard navigation/activation while recording; WH_KEYBOARD_LL captures raw keys.
        if (_viewModel.IsRecording)
        {
            e.Handled = true;
        }
    }

    private void NumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !DigitsOnlyRegex.IsMatch(e.Text);
    }

    private void SignedNumericOnly_PreviewTextInput(object sender, TextCompositionEventArgs e)
    {
        e.Handled = !SignedDigitsRegex.IsMatch(e.Text);
    }

    private void OpenSettings_Click(object sender, RoutedEventArgs e)
    {
        if (_settingsWindow is { IsLoaded: true })
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
            {
                _settingsWindow.WindowState = WindowState.Normal;
            }

            _settingsWindow.Activate();
            return;
        }

        _settingsWindow = new SettingsWindow
        {
            DataContext = _viewModel,
            Owner = this
        };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show();
    }

    private void RunningAppsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (RunningAppsCombo.SelectedItem is DetectedAppInfo selected)
        {
            _viewModel.SelectRunningAppCommand.Execute(selected);
        }
    }

    private void OpenProfileEditor(bool editExisting, bool startOnLinkTab)
    {
        var editingProfile = editExisting ? _viewModel.ActiveProfile : null;
        var editingAssoc = editExisting ? _viewModel.ActiveAssociation : null;
        var platform = _viewModel.ActiveDetectedPlatform;

        var editorVm = new ProfileEditorViewModel(
            Dispatcher,
            _onlineSearchService,
            _iconService,
            _viewModel.DetectedApp,
            platform,
            _viewModel.DetectedAppIconFileName,
            _profileManager.Profiles,
            _profileManager,
            editingProfile,
            editingAssoc,
            generalPresetsCount: _viewModel.GeneralFavouritesCount);

        if (startOnLinkTab)
        {
            if (editorVm.HasLinkableProfiles)
            {
                editorVm.IsLinkExistingMode = true;
            }
            else
            {
                editorVm.SetNoticeMessage("No other saved profiles exist to link yet. Create a new profile below first, then you can link it across platforms.");
            }
        }

        var window = new CreateEditProfileWindow(editorVm) { Owner = this };
        if (window.ShowDialog() != true)
        {
            return;
        }

        if (window.AcceptedLinkExisting && editorVm.SelectedExistingProfile is not null)
        {
            _viewModel.CompleteLinkExistingProfile(
                editorVm.SelectedExistingProfile.Profile,
                editorVm.WindowTitleContains,
                editorVm.UsePlatformOverlay);
        }
        else if (editExisting)
        {
            _viewModel.CompleteEditActiveProfile(
                editorVm.ProfileName,
                window.ChosenIcon,
                editorVm.WindowTitleContains,
                editorVm.UsePlatformOverlay,
                editorVm.Notes);
        }
        else
        {
            _viewModel.CompleteCreateProfile(
                editorVm.ProfileName,
                window.ChosenIcon,
                editorVm.WindowTitleContains,
                editorVm.UsePlatformOverlay,
                editorVm.Notes,
                window.CopyFromGeneral);
        }
    }

    private void OpenManageProfilesDialog()
    {
        var window = new ManageProfilesWindow(_viewModel) { Owner = this };
        window.ShowDialog();
    }

    private void OpenImportFromGeneralDialog()
    {
        if (_viewModel.ActiveProfile is null)
        {
            return;
        }

        var snapshot = _viewModel.GetGeneralFavouritesSnapshot();
        var window = new ImportFromGeneralWindow(_viewModel.ActiveProfile.Name, snapshot) { Owner = this };
        if (window.ShowDialog() == true && window.SelectedFavouriteIds.Count > 0)
        {
            _viewModel.TransferPresetsFromGeneral(window.SelectedFavouriteIds, window.MoveFromGeneral);
        }
    }

    private void OpenOnlineSuggestions()
    {
        var initialQuery = _viewModel.ActiveProfile?.Name
                           ?? _viewModel.DetectedApp?.DisplayName
                           ?? string.Empty;

        var vm = new OnlineSuggestionsViewModel(_onlineSuggestionService, initialQuery);
        var window = new OnlineSuggestionsWindow(vm, suggestion =>
        {
            _viewModel.ApplyOnlineSuggestion(suggestion);
        })
        {
            Owner = this
        };
        window.ShowDialog();
    }

    private void OpenImportPresetDialog()
    {
        var vm = new ImportPresetViewModel(_presetShareService, _iconService, _viewModel.DetectedApp);
        var window = new ImportPresetWindow(vm) { Owner = this };
        if (window.ShowDialog() == true && window.ImportedProfile is not null)
        {
            _viewModel.ApplyImportedProfile(
                window.ImportedProfile,
                window.LinkToDetectedApp,
                window.WindowTitleRule);
        }
    }

    private void OnShareCodeCopied(string profileName, PresetShareEncodeResult encoded)
    {
        var iconNote = encoded.IconOmittedDueToSize
            ? "\n(Note: the custom icon was omitted to keep the share code compact.)"
            : string.Empty;

        MessageBox.Show(
            this,
            $"The complete sharing code for \"{profileName}\" has been copied to your clipboard and is ready to share.{iconNote}",
            "Share Code Copied",
            MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    private void OnEditFavouriteRequested(FavouriteItem item)
    {
        var window = new RenameFavouriteWindow(item) { Owner = this };
        if (window.ShowDialog() == true)
        {
            _viewModel.CompleteRenameFavourite(item, window.NewName);
        }
    }

    private PresetOverlapChoice? OnResolvePresetOverlapRequested(PresetOverlapConflict conflict)
    {
        var window = new PresetOverlapDialogWindow(conflict);
        if (IsVisible && WindowState != WindowState.Minimized)
        {
            window.Owner = this;
            window.WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.Topmost = true;
            window.ShowInTaskbar = true;
        }

        return window.ShowDialog() == true ? window.SelectedChoice : null;
    }

    private void OnEditSavedMacroRequested(MacroDefinition macro)
    {
        var vm = new EditMacroViewModel(macro.Name, macro.Events, _keyboardHook);
        var window = new EditMacroWindow(vm) { Owner = this };
        if (window.ShowDialog() == true)
        {
            _viewModel.CompleteEditSavedMacro(macro, window.EditedEvents);
        }
    }

    private void OnEditDraftMacroRequested(string draftName, IReadOnlyList<MacroEvent> draftEvents)
    {
        var vm = new EditMacroViewModel(draftName, draftEvents, _keyboardHook);
        var window = new EditMacroWindow(vm) { Owner = this };
        if (window.ShowDialog() == true)
        {
            _viewModel.CompleteEditDraftMacro(window.EditedEvents);
        }
    }

    private void OnRecordingStarted()
    {
        CloseRecordingOverlays();

        var mainHwnd = new WindowInteropHelper(this).Handle;
        var targetHwnd = FindTargetWindowBehindApp(mainHwnd);
        var screenBounds = WinForms.Screen.FromHandle(targetHwnd != IntPtr.Zero ? targetHwnd : mainHwnd).Bounds;

        _wasMinimizedForRecording = true;
        WindowState = WindowState.Minimized;

        if (targetHwnd != IntPtr.Zero)
        {
            if (NativeMethods.IsIconic(targetHwnd))
            {
                _ = NativeMethods.ShowWindow(targetHwnd, NativeMethods.SW_RESTORE);
            }

            _ = NativeMethods.SetForegroundWindow(targetHwnd);
        }

        _recordingBorderOverlay = new RecordingBorderOverlayWindow();
        _recordingBorderOverlay.Show();
        _recordingBorderOverlay.PositionOnScreen(screenBounds);
        _recordingBorderOverlay.SetAccentState(_viewModel.IsRecordingWarningState);

        _recordingControlBar = new RecordingControlBarWindow { DataContext = _viewModel };
        _recordingControlBar.StopRequested += OnOverlayStopRequested;
        _recordingControlBar.PauseResumeRequested += OnOverlayPauseResumeRequested;
        _recordingControlBar.Show();
        _recordingControlBar.PositionAtTopCenter(screenBounds);
    }

    private void OnRecordingOverlayStateChanged()
    {
        Dispatcher.BeginInvoke(() =>
        {
            _recordingBorderOverlay?.SetAccentState(_viewModel.IsRecordingWarningState);
        });
    }

    private void OnOverlayPauseResumeRequested()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_viewModel.CanPauseRecording)
            {
                _viewModel.TogglePauseRecordingCommand.Execute(null);
            }
        });
    }

    private void OnRecordingStopped()
    {
        CloseRecordingOverlays();

        if (_wasMinimizedForRecording || WindowState == WindowState.Minimized || !IsVisible)
        {
            _wasMinimizedForRecording = false;
            Show();
            ShowInTaskbar = true;
            WindowState = WindowState.Normal;
            Activate();
            Topmost = true;
            Topmost = false;
            Focus();
        }
    }

    private void OnOverlayStopRequested()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (_viewModel.IsRecording)
            {
                _viewModel.ToggleRecordCommand.Execute(null);
            }
        });
    }

    private void CloseRecordingOverlays()
    {
        if (_recordingControlBar is not null)
        {
            _recordingControlBar.StopRequested -= OnOverlayStopRequested;
            _recordingControlBar.PauseResumeRequested -= OnOverlayPauseResumeRequested;
            _recordingControlBar.Close();
            _recordingControlBar = null;
        }

        if (_recordingBorderOverlay is not null)
        {
            _recordingBorderOverlay.Close();
            _recordingBorderOverlay = null;
        }
    }

    private IntPtr FindTargetWindowBehindApp(IntPtr mainHwnd)
    {
        var detectedHandle = _viewModel.DetectedApp?.WindowHandle ?? IntPtr.Zero;
        if (detectedHandle != IntPtr.Zero &&
            detectedHandle != mainHwnd &&
            NativeMethods.IsWindow(detectedHandle) &&
            NativeMethods.IsWindowVisible(detectedHandle))
        {
            return detectedHandle;
        }

        var ownPid = (uint)Environment.ProcessId;
        var current = mainHwnd != IntPtr.Zero
            ? NativeMethods.GetWindow(mainHwnd, NativeMethods.GW_HWNDNEXT)
            : IntPtr.Zero;

        while (current != IntPtr.Zero)
        {
            if (NativeMethods.IsWindowVisible(current))
            {
                _ = NativeMethods.GetWindowThreadProcessId(current, out var pid);
                if (pid != 0 && pid != ownPid)
                {
                    var len = NativeMethods.GetWindowTextLengthW(current);
                    if (len > 0)
                    {
                        var sb = new StringBuilder(len + 1);
                        if (NativeMethods.GetWindowTextW(current, sb, sb.Capacity) > 0 &&
                            !string.IsNullOrWhiteSpace(sb.ToString()))
                        {
                            return current;
                        }
                    }
                }
            }

            current = NativeMethods.GetWindow(current, NativeMethods.GW_HWNDNEXT);
        }

        return IntPtr.Zero;
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        CloseRecordingOverlays();
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.ShareCodeCopied -= OnShareCodeCopied;
        _viewModel.EditFavouriteRequested -= OnEditFavouriteRequested;
        _viewModel.RecordingStarted -= OnRecordingStarted;
        _viewModel.RecordingStopped -= OnRecordingStopped;
        _viewModel.RecordingOverlayStateChanged -= OnRecordingOverlayStateChanged;
        _viewModel.EditSavedMacroRequested -= OnEditSavedMacroRequested;
        _viewModel.EditDraftMacroRequested -= OnEditDraftMacroRequested;
        _viewModel.ResolvePresetOverlapRequested = null;
        _trayService.Dispose();
        _viewModel.Dispose();
        _inputSender.ReleaseAllHeldKeys();
    }

    private void OnProcessExit(object? sender, EventArgs e)
    {
        _trayService.Dispose();
        _inputSender.ReleaseAllHeldKeys();
    }
}
