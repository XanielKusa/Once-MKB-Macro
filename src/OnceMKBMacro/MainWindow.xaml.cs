using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Input;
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
            settingsStore);

        DataContext = _viewModel;

        _trayService = new SystemTrayService();
        _trayService.RestoreRequested += () => Dispatcher.BeginInvoke(RestoreFromTray);
        _trayService.ToggleStartStopRequested += () => Dispatcher.BeginInvoke(() => _viewModel.ToggleStartStopCommand.Execute(null));
        _trayService.EmergencyStopRequested += () => Dispatcher.BeginInvoke(() => _viewModel.EmergencyStopCommand.Execute(null));
        _trayService.ExitRequested += () => Dispatcher.BeginInvoke(Close);
        _trayService.UpdateStatus(_viewModel.StatusLabel, _viewModel.ToggleButtonText, _viewModel.EmergencyStopHotkeyDisplay);

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;

        StateChanged += OnWindowStateChanged;
        Closing += OnWindowClosing;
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

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        AppDomain.CurrentDomain.ProcessExit -= OnProcessExit;
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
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
