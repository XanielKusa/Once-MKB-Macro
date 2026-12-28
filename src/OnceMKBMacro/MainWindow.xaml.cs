using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;
using OnceMKBMacro.ViewModels;

namespace OnceMKBMacro;

public partial class MainWindow : Window
{
    private static readonly Regex DigitsOnlyRegex = new("^[0-9]+$", RegexOptions.Compiled);
    private static readonly Regex SignedDigitsRegex = new("^[0-9-]+$", RegexOptions.Compiled);
    private readonly MainViewModel _viewModel;
    private readonly IInputSenderService _inputSender;
    private readonly SystemTrayService _trayService;
    private readonly IIconService _iconService;
    private readonly IProfileManagerService _profileManager;
    private readonly IOnlineGameSearchService _onlineSearchService;
    private readonly IOnlinePresetSuggestionService _onlineSuggestionService;
    private readonly IPresetShareService _presetShareService;
    private ChangelogWindow? _changelogWindow;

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
            _presetShareService);

        DataContext = _viewModel;

        _viewModel.OpenCreateProfileRequested += () => OpenProfileEditor(editExisting: false, startOnLinkTab: false);
        _viewModel.OpenLinkExistingProfileRequested += () => OpenProfileEditor(editExisting: false, startOnLinkTab: true);
        _viewModel.OpenEditProfileRequested += () => OpenProfileEditor(editExisting: true, startOnLinkTab: false);
        _viewModel.OpenOnlineSuggestionsRequested += OpenOnlineSuggestions;
        _viewModel.OpenImportCodeRequested += OpenImportPresetDialog;
        _viewModel.ShareCodeCopied += OnShareCodeCopied;
        _viewModel.EditFavouriteRequested += OnEditFavouriteRequested;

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

    private void OpenChangelog_Click(object sender, RoutedEventArgs e)
    {
        if (_changelogWindow is { IsLoaded: true })
        {
            if (_changelogWindow.WindowState == WindowState.Minimized)
            {
                _changelogWindow.WindowState = WindowState.Normal;
            }

            _changelogWindow.Activate();
            return;
        }

        _changelogWindow = new ChangelogWindow { Owner = this };
        _changelogWindow.Closed += (_, _) => _changelogWindow = null;
        _changelogWindow.Show();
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
            editingAssoc);

        if (startOnLinkTab && editorVm.HasLinkableProfiles)
        {
            editorVm.IsLinkExistingMode = true;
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
                editorVm.Notes);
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

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.ShareCodeCopied -= OnShareCodeCopied;
        _viewModel.EditFavouriteRequested -= OnEditFavouriteRequested;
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
