using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using GeminiKBMacro.Models;
using GeminiKBMacro.Services;

namespace GeminiKBMacro.ViewModels;

public enum RuntimeStatusKind
{
    Stopped,
    Running,
    WaitingForWindow,
    Recording
}

public enum AppWorkMode
{
    Spammer,
    MouseClicker,
    MacroRecorder
}

/// <summary>
/// Main ViewModel coordinating keyboard spammer, separate mouse auto-clicker,
/// macro record/playback, global hotkeys, window-focus gating, and %AppData% persistence.
/// </summary>
public sealed class MainViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly Dispatcher _dispatcher;
    private readonly ISpamEngineService _spamEngine;
    private readonly IMouseSpamEngineService _mouseSpamEngine;
    private readonly IMacroRecorderService _macroRecorder;
    private readonly IMacroPlaybackService _macroPlayback;
    private readonly IGlobalKeyboardHookService _keyboardHook;
    private readonly IGlobalMouseHookService _mouseHook;
    private readonly IWindowFocusService _windowFocusService;
    private readonly ISoundFeedbackService _soundFeedback;
    private readonly ISettingsStoreService _settingsStore;
    private readonly DispatcherTimer _saveDebounceTimer;

    private AppWorkMode _activeMode = AppWorkMode.Spammer;

    // Keyboard Spammer state
    private KeyBinding _targetKey;
    private string _minutesText = "0";
    private string _secondsText = "0";
    private string _millisecondsText = "100";
    private bool _randomOffsetEnabled;
    private string _randomOffsetMsText = "15";
    private long _pressCount;

    // Separate Mouse Auto Clicker state
    private MouseButtonOption _selectedMouseButtonOption;
    private MouseClickType _selectedMouseClickType = MouseClickType.Single;
    private string _mouseMinutesText = "0";
    private string _mouseSecondsText = "0";
    private string _mouseMillisecondsText = "100";
    private bool _mouseRandomOffsetEnabled;
    private string _mouseRandomOffsetMsText = "15";
    private bool _mouseUseFixedPosition;
    private string _mouseFixedXText = "0";
    private string _mouseFixedYText = "0";
    private bool _isPickingMousePosition;
    private long _mouseClickCount;

    // Hotkeys & Shared Options
    private KeyBinding _triggerHotkey;
    private KeyBinding _emergencyStopHotkey;
    private KeyAssignmentRole? _activeCaptureRole;
    private bool _onlyWhenWindowFocused;
    private WindowInfo? _selectedWindow;
    private string? _savedTargetWindowProcessName;
    private bool _soundOnToggle = true;
    private bool _minimizeToTray = true;

    // Favourites & Macros
    private string _newFavouriteName = string.Empty;
    private MacroDefinition? _selectedMacro;
    private IReadOnlyList<MacroEvent>? _draftEvents;
    private int _recordingPressCount;
    private long _recordingDurationMs;
    private string _newMacroName = string.Empty;
    private string _renameMacroName = string.Empty;
    private MacroPlaybackMode _selectedPlaybackMode = MacroPlaybackMode.Once;
    private string _macroRepeatCountText = "3";
    private bool _recordMouseInMacros = true;
    private bool _replayMouseAtRecordedPosition;
    private int _playbackIteration;
    private int? _playbackTotalIterations;

    private string? _validationMessage;
    private bool _isHydrating;
    private bool _hasPendingSave;
    private bool _disposed;

    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel(
        Dispatcher dispatcher,
        ISpamEngineService spamEngine,
        IMouseSpamEngineService mouseSpamEngine,
        IMacroRecorderService macroRecorder,
        IMacroPlaybackService macroPlayback,
        IGlobalKeyboardHookService keyboardHook,
        IGlobalMouseHookService mouseHook,
        IWindowFocusService windowFocusService,
        ISoundFeedbackService soundFeedback,
        ISettingsStoreService settingsStore)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _spamEngine = spamEngine ?? throw new ArgumentNullException(nameof(spamEngine));
        _mouseSpamEngine = mouseSpamEngine ?? throw new ArgumentNullException(nameof(mouseSpamEngine));
        _macroRecorder = macroRecorder ?? throw new ArgumentNullException(nameof(macroRecorder));
        _macroPlayback = macroPlayback ?? throw new ArgumentNullException(nameof(macroPlayback));
        _keyboardHook = keyboardHook ?? throw new ArgumentNullException(nameof(keyboardHook));
        _mouseHook = mouseHook ?? throw new ArgumentNullException(nameof(mouseHook));
        _windowFocusService = windowFocusService ?? throw new ArgumentNullException(nameof(windowFocusService));
        _soundFeedback = soundFeedback ?? throw new ArgumentNullException(nameof(soundFeedback));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));

        _targetKey = KeyBindingFactory.DefaultTargetKey;
        _triggerHotkey = KeyBindingFactory.DefaultTriggerHotkey;
        _emergencyStopHotkey = KeyBindingFactory.DefaultEmergencyStopHotkey;
        _selectedMouseButtonOption = MouseButtonLabels.All[0];

        OpenWindows = new ObservableCollection<WindowInfo>();
        Favourites = new ObservableCollection<FavouriteItem>();
        SavedMacros = new ObservableCollection<MacroDefinition>();

        _saveDebounceTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _saveDebounceTimer.Tick += OnSaveDebounceTick;

        SelectSpammerModeCommand = new RelayCommand(() => SwitchMode(AppWorkMode.Spammer));
        SelectMouseModeCommand = new RelayCommand(() => SwitchMode(AppWorkMode.MouseClicker));
        SelectMacroModeCommand = new RelayCommand(() => SwitchMode(AppWorkMode.MacroRecorder));

        ToggleStartStopCommand = new RelayCommand(ToggleStartStop);
        EmergencyStopCommand = new RelayCommand(ExecuteEmergencyStop);
        StartCaptureTargetKeyCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.TargetKey));
        StartCaptureTriggerCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.TriggerHotkey));
        StartCaptureEmergencyStopCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.EmergencyStopHotkey));
        CancelCaptureCommand = new RelayCommand(CancelCapture);
        RefreshWindowsCommand = new RelayCommand(RefreshOpenWindows);

        PickMousePositionCommand = new RelayCommand(BeginMousePositionPick);
        CancelMousePositionPickCommand = new RelayCommand(CancelMousePositionPick);

        SaveKeyFavouriteCommand = new RelayCommand(SaveKeyFavourite);
        SavePresetFavouriteCommand = new RelayCommand(SavePresetFavourite);
        SaveMousePresetFavouriteCommand = new RelayCommand(SaveMousePresetFavourite);
        SaveMacroFavouriteCommand = new RelayCommand(SaveMacroFavourite);
        LoadFavouriteCommand = new RelayCommand<FavouriteItem>(LoadFavourite);
        DeleteFavouriteCommand = new RelayCommand<FavouriteItem>(DeleteFavourite);
        OpenSettingsFolderCommand = new RelayCommand(OpenSettingsFolder);

        ToggleRecordCommand = new RelayCommand(ToggleRecord);
        SaveRecordedMacroCommand = new RelayCommand(SaveRecordedMacro);
        DiscardRecordedDraftCommand = new RelayCommand(DiscardRecordedDraft);
        RenameSelectedMacroCommand = new RelayCommand(RenameSelectedMacro);
        DeleteMacroCommand = new RelayCommand<MacroDefinition>(DeleteMacro);

        LoadInitialSettings();

        _spamEngine.StateChanged += OnEngineStateChanged;
        _spamEngine.PressCountChanged += OnEnginePressCountChanged;

        _mouseSpamEngine.StateChanged += OnEngineStateChanged;
        _mouseSpamEngine.ClickCountChanged += OnMouseClickCountChanged;

        _macroRecorder.StateChanged += OnMacroRecorderStateChanged;
        _macroRecorder.ProgressChanged += OnMacroRecorderProgressChanged;

        _macroPlayback.StateChanged += OnMacroPlaybackStateChanged;
        _macroPlayback.IterationChanged += OnMacroPlaybackIterationChanged;

        _keyboardHook.TriggerPressed += OnTriggerHotkeyPressed;
        _keyboardHook.EmergencyStopPressed += OnEmergencyStopHotkeyPressed;
        _keyboardHook.PhysicalKeyEvent += OnPhysicalKeyEvent;
        _keyboardHook.UpdateHotkeys(_triggerHotkey, _emergencyStopHotkey);
        _keyboardHook.Install();

        _mouseHook.PhysicalMouseEvent += OnPhysicalMouseEvent;

        RefreshOpenWindows();
        PrivilegeLabel = AdminHelper.IsRunningAsAdministrator() ? "Administrator" : "Standard";
        IsAdministrator = AdminHelper.IsRunningAsAdministrator();
    }

    public ObservableCollection<WindowInfo> OpenWindows { get; }
    public ObservableCollection<FavouriteItem> Favourites { get; }
    public ObservableCollection<MacroDefinition> SavedMacros { get; }
    public IReadOnlyList<MouseButtonOption> AvailableMouseButtons => MouseButtonLabels.All;

    public RelayCommand SelectSpammerModeCommand { get; }
    public RelayCommand SelectMouseModeCommand { get; }
    public RelayCommand SelectMacroModeCommand { get; }
    public RelayCommand ToggleStartStopCommand { get; }
    public RelayCommand EmergencyStopCommand { get; }
    public RelayCommand StartCaptureTargetKeyCommand { get; }
    public RelayCommand StartCaptureTriggerCommand { get; }
    public RelayCommand StartCaptureEmergencyStopCommand { get; }
    public RelayCommand CancelCaptureCommand { get; }
    public RelayCommand RefreshWindowsCommand { get; }
    public RelayCommand PickMousePositionCommand { get; }
    public RelayCommand CancelMousePositionPickCommand { get; }

    public RelayCommand SaveKeyFavouriteCommand { get; }
    public RelayCommand SavePresetFavouriteCommand { get; }
    public RelayCommand SaveMousePresetFavouriteCommand { get; }
    public RelayCommand SaveMacroFavouriteCommand { get; }
    public RelayCommand<FavouriteItem> LoadFavouriteCommand { get; }
    public RelayCommand<FavouriteItem> DeleteFavouriteCommand { get; }
    public RelayCommand OpenSettingsFolderCommand { get; }

    public RelayCommand ToggleRecordCommand { get; }
    public RelayCommand SaveRecordedMacroCommand { get; }
    public RelayCommand DiscardRecordedDraftCommand { get; }
    public RelayCommand RenameSelectedMacroCommand { get; }
    public RelayCommand<MacroDefinition> DeleteMacroCommand { get; }

    public bool IsAdministrator { get; }
    public string PrivilegeLabel { get; }
    public string SettingsFilePath => _settingsStore.SettingsFilePath;

    public AppWorkMode ActiveMode
    {
        get => _activeMode;
        private set
        {
            if (SetField(ref _activeMode, value))
            {
                OnPropertyChanged(nameof(IsSpammerMode));
                OnPropertyChanged(nameof(IsMouseMode));
                OnPropertyChanged(nameof(IsMacroMode));
                NotifyStatusProperties();
            }
        }
    }

    public bool IsSpammerMode => _activeMode == AppWorkMode.Spammer;
    public bool IsMouseMode => _activeMode == AppWorkMode.MouseClicker;
    public bool IsMacroMode => _activeMode == AppWorkMode.MacroRecorder;

    #region Keyboard Spammer Properties

    public KeyBinding TargetKey
    {
        get => _targetKey;
        private set
        {
            if (SetField(ref _targetKey, value))
            {
                OnPropertyChanged(nameof(TargetKeyDisplay));
                OnPropertyChanged(nameof(TargetKeyScanCode));
            }
        }
    }

    public string TargetKeyDisplay => _targetKey.DisplayName;
    public string TargetKeyScanCode => $"Scan {_targetKey.FormattedScanCode}";

    public string MinutesText
    {
        get => _minutesText;
        set
        {
            if (SetField(ref _minutesText, value))
            {
                OnIntervalChanged();
            }
        }
    }

    public string SecondsText
    {
        get => _secondsText;
        set
        {
            if (SetField(ref _secondsText, value))
            {
                OnIntervalChanged();
            }
        }
    }

    public string MillisecondsText
    {
        get => _millisecondsText;
        set
        {
            if (SetField(ref _millisecondsText, value))
            {
                OnIntervalChanged();
            }
        }
    }

    public bool RandomOffsetEnabled
    {
        get => _randomOffsetEnabled;
        set
        {
            if (SetField(ref _randomOffsetEnabled, value))
            {
                OnIntervalChanged(immediateSave: true);
            }
        }
    }

    public string RandomOffsetMsText
    {
        get => _randomOffsetMsText;
        set
        {
            if (SetField(ref _randomOffsetMsText, value))
            {
                OnIntervalChanged();
            }
        }
    }

    public int EffectiveIntervalMs => IntervalCalculator.CalculateEffectiveIntervalMs(
        ParseNonNegativeInt(_minutesText),
        ParseNonNegativeInt(_secondsText),
        ParseNonNegativeInt(_millisecondsText));

    public bool IsClampedToMinimum
    {
        get
        {
            var raw = IntervalCalculator.CalculateRawIntervalMs(
                ParseNonNegativeInt(_minutesText),
                ParseNonNegativeInt(_secondsText),
                ParseNonNegativeInt(_millisecondsText));
            return raw < IntervalCalculator.MinimumIntervalMs;
        }
    }

    public string EffectiveIntervalSummary
    {
        get
        {
            var effective = EffectiveIntervalMs;
            var formatted = FormatDuration(effective);
            return IsClampedToMinimum
                ? $"{formatted} (clamped to {IntervalCalculator.MinimumIntervalMs} ms min)"
                : formatted;
        }
    }

    public string EffectiveRangeSummary
    {
        get
        {
            var offset = ParseNonNegativeInt(_randomOffsetMsText);
            var (minMs, maxMs) = IntervalCalculator.CalculateEffectiveRange(
                EffectiveIntervalMs,
                _randomOffsetEnabled,
                offset);
            return minMs == maxMs
                ? FormatDuration(minMs)
                : $"{FormatDuration(minMs)} – {FormatDuration(maxMs)}";
        }
    }

    #endregion

    #region Mouse Auto Clicker Properties

    public MouseButtonOption SelectedMouseButtonOption
    {
        get => _selectedMouseButtonOption;
        set
        {
            if (value is not null && SetField(ref _selectedMouseButtonOption, value))
            {
                PushLiveMouseConfigIfRunning();
                NotifyStatusProperties();
                SaveSettingsNow();
            }
        }
    }

    public MouseClickType SelectedMouseClickType
    {
        get => _selectedMouseClickType;
        set
        {
            if (SetField(ref _selectedMouseClickType, value))
            {
                OnPropertyChanged(nameof(IsMouseSingleClick));
                OnPropertyChanged(nameof(IsMouseDoubleClick));
                PushLiveMouseConfigIfRunning();
                NotifyStatusProperties();
                SaveSettingsNow();
            }
        }
    }

    public bool IsMouseSingleClick
    {
        get => _selectedMouseClickType == MouseClickType.Single;
        set
        {
            if (value) SelectedMouseClickType = MouseClickType.Single;
        }
    }

    public bool IsMouseDoubleClick
    {
        get => _selectedMouseClickType == MouseClickType.Double;
        set
        {
            if (value) SelectedMouseClickType = MouseClickType.Double;
        }
    }

    public bool MouseUseFixedPosition
    {
        get => _mouseUseFixedPosition;
        set
        {
            if (SetField(ref _mouseUseFixedPosition, value))
            {
                PushLiveMouseConfigIfRunning();
                SaveSettingsNow();
            }
        }
    }

    public string MouseFixedXText
    {
        get => _mouseFixedXText;
        set
        {
            if (SetField(ref _mouseFixedXText, value))
            {
                PushLiveMouseConfigIfRunning();
                ScheduleDebouncedSave();
            }
        }
    }

    public string MouseFixedYText
    {
        get => _mouseFixedYText;
        set
        {
            if (SetField(ref _mouseFixedYText, value))
            {
                PushLiveMouseConfigIfRunning();
                ScheduleDebouncedSave();
            }
        }
    }

    public bool IsPickingMousePosition
    {
        get => _isPickingMousePosition;
        private set
        {
            if (SetField(ref _isPickingMousePosition, value))
            {
                OnPropertyChanged(nameof(PickMousePositionButtonText));
            }
        }
    }

    public string PickMousePositionButtonText => IsPickingMousePosition ? "Click anywhere…" : "Pick Position";

    public string MouseMinutesText
    {
        get => _mouseMinutesText;
        set
        {
            if (SetField(ref _mouseMinutesText, value))
            {
                OnMouseIntervalChanged();
            }
        }
    }

    public string MouseSecondsText
    {
        get => _mouseSecondsText;
        set
        {
            if (SetField(ref _mouseSecondsText, value))
            {
                OnMouseIntervalChanged();
            }
        }
    }

    public string MouseMillisecondsText
    {
        get => _mouseMillisecondsText;
        set
        {
            if (SetField(ref _mouseMillisecondsText, value))
            {
                OnMouseIntervalChanged();
            }
        }
    }

    public bool MouseRandomOffsetEnabled
    {
        get => _mouseRandomOffsetEnabled;
        set
        {
            if (SetField(ref _mouseRandomOffsetEnabled, value))
            {
                OnMouseIntervalChanged(immediateSave: true);
            }
        }
    }

    public string MouseRandomOffsetMsText
    {
        get => _mouseRandomOffsetMsText;
        set
        {
            if (SetField(ref _mouseRandomOffsetMsText, value))
            {
                OnMouseIntervalChanged();
            }
        }
    }

    public int MouseEffectiveIntervalMs => IntervalCalculator.CalculateEffectiveIntervalMs(
        ParseNonNegativeInt(_mouseMinutesText),
        ParseNonNegativeInt(_mouseSecondsText),
        ParseNonNegativeInt(_mouseMillisecondsText));

    public bool IsMouseClampedToMinimum
    {
        get
        {
            var raw = IntervalCalculator.CalculateRawIntervalMs(
                ParseNonNegativeInt(_mouseMinutesText),
                ParseNonNegativeInt(_mouseSecondsText),
                ParseNonNegativeInt(_mouseMillisecondsText));
            return raw < IntervalCalculator.MinimumIntervalMs;
        }
    }

    public string MouseEffectiveIntervalSummary
    {
        get
        {
            var effective = MouseEffectiveIntervalMs;
            var formatted = FormatDuration(effective);
            return IsMouseClampedToMinimum
                ? $"{formatted} (clamped to {IntervalCalculator.MinimumIntervalMs} ms min)"
                : formatted;
        }
    }

    public string MouseEffectiveRangeSummary
    {
        get
        {
            var offset = ParseNonNegativeInt(_mouseRandomOffsetMsText);
            var (minMs, maxMs) = IntervalCalculator.CalculateEffectiveRange(
                MouseEffectiveIntervalMs,
                _mouseRandomOffsetEnabled,
                offset);
            return minMs == maxMs
                ? FormatDuration(minMs)
                : $"{FormatDuration(minMs)} – {FormatDuration(maxMs)}";
        }
    }

    #endregion

    #region Hotkeys & Shared Options

    public KeyBinding TriggerHotkey
    {
        get => _triggerHotkey;
        private set
        {
            if (SetField(ref _triggerHotkey, value))
            {
                OnPropertyChanged(nameof(TriggerHotkeyDisplay));
                OnPropertyChanged(nameof(ToggleButtonText));
                OnPropertyChanged(nameof(FooterHintText));
            }
        }
    }

    public string TriggerHotkeyDisplay => _triggerHotkey.DisplayName;

    public KeyBinding EmergencyStopHotkey
    {
        get => _emergencyStopHotkey;
        private set
        {
            if (SetField(ref _emergencyStopHotkey, value))
            {
                OnPropertyChanged(nameof(EmergencyStopHotkeyDisplay));
                OnPropertyChanged(nameof(FooterHintText));
            }
        }
    }

    public string EmergencyStopHotkeyDisplay => _emergencyStopHotkey.DisplayName;

    public bool IsCapturingTargetKey => _activeCaptureRole == KeyAssignmentRole.TargetKey;
    public bool IsCapturingTrigger => _activeCaptureRole == KeyAssignmentRole.TriggerHotkey;
    public bool IsCapturingEmergencyStop => _activeCaptureRole == KeyAssignmentRole.EmergencyStopHotkey;
    public bool IsCapturingAny => _activeCaptureRole is not null;

    public string SetTargetKeyButtonText => IsCapturingTargetKey ? "Press any key…" : "Set Key";
    public string RebindTriggerButtonText => IsCapturingTrigger ? "Press any key…" : "Rebind";
    public string RebindEmergencyButtonText => IsCapturingEmergencyStop ? "Press any key…" : "Rebind";

    public bool OnlyWhenWindowFocused
    {
        get => _onlyWhenWindowFocused;
        set
        {
            if (SetField(ref _onlyWhenWindowFocused, value))
            {
                if (value && _selectedWindow is null && !_isHydrating)
                {
                    RefreshOpenWindows();
                }

                ValidateFocusSelection();
                PushLiveConfigIfRunning();
                PushLiveMouseConfigIfRunning();
                NotifyStatusProperties();
                SaveSettingsNow();
            }
        }
    }

    public WindowInfo? SelectedWindow
    {
        get => _selectedWindow;
        set
        {
            if (SetField(ref _selectedWindow, value))
            {
                if (value is not null)
                {
                    _savedTargetWindowProcessName = value.ProcessName;
                }

                ValidateFocusSelection();
                PushLiveConfigIfRunning();
                PushLiveMouseConfigIfRunning();
                SaveSettingsNow();
            }
        }
    }

    public bool SoundOnToggle
    {
        get => _soundOnToggle;
        set
        {
            if (SetField(ref _soundOnToggle, value))
            {
                SaveSettingsNow();
            }
        }
    }

    public bool MinimizeToTray
    {
        get => _minimizeToTray;
        set
        {
            if (SetField(ref _minimizeToTray, value))
            {
                SaveSettingsNow();
            }
        }
    }

    #endregion

    #region Favourites & Macros

    public string NewFavouriteName
    {
        get => _newFavouriteName;
        set => SetField(ref _newFavouriteName, value);
    }

    public bool HasFavourites => Favourites.Count > 0;
    public bool IsFavouritesEmpty => Favourites.Count == 0;
    public string FavouritesCountLabel => Favourites.Count == 1 ? "1 saved" : $"{Favourites.Count} saved";

    public bool IsRecording => _macroRecorder.IsRecording;
    public bool HasRecordedDraft => !IsRecording && _draftEvents is not null && _draftEvents.Count > 0;
    public string RecordButtonText => IsRecording ? "Stop Recording" : "Record Macro";

    public string RecordingStatusText
    {
        get
        {
            if (IsRecording)
            {
                var p = _recordingPressCount == 1 ? "1 input" : $"{_recordingPressCount} inputs";
                return $"Recording… {p} ({MacroDefinition.FormatDuration(_recordingDurationMs)})";
            }

            if (HasRecordedDraft)
            {
                var presses = _draftEvents!.Count(e => e.Action == MacroKeyAction.Down);
                var p = presses == 1 ? "1 input" : $"{presses} inputs";
                var ms = _draftEvents!.Sum(e => Math.Max(0, e.DelayFromPreviousMs));
                return $"Draft ready: {p} ({MacroDefinition.FormatDuration(ms)})";
            }

            return $"Press Record, perform inputs, then stop ({_triggerHotkey.DisplayName} also stops recording).";
        }
    }

    public string NewMacroName
    {
        get => _newMacroName;
        set => SetField(ref _newMacroName, value);
    }

    public string RenameMacroName
    {
        get => _renameMacroName;
        set => SetField(ref _renameMacroName, value);
    }

    public MacroDefinition? SelectedMacro
    {
        get => _selectedMacro;
        set
        {
            if (SetField(ref _selectedMacro, value))
            {
                RenameMacroName = value?.Name ?? string.Empty;
                OnPropertyChanged(nameof(HasSelectedMacro));
                NotifyStatusProperties();
                SaveSettingsNow();
            }
        }
    }

    public bool HasSelectedMacro => _selectedMacro is not null;
    public bool HasSavedMacros => SavedMacros.Count > 0;
    public bool IsSavedMacrosEmpty => SavedMacros.Count == 0;
    public string SavedMacrosCountLabel => SavedMacros.Count == 1 ? "1 macro" : $"{SavedMacros.Count} macros";

    public MacroPlaybackMode SelectedPlaybackMode
    {
        get => _selectedPlaybackMode;
        set
        {
            if (SetField(ref _selectedPlaybackMode, value))
            {
                OnPropertyChanged(nameof(IsPlaybackOnce));
                OnPropertyChanged(nameof(IsPlaybackRepeatCount));
                OnPropertyChanged(nameof(IsPlaybackLoop));
                NotifyStatusProperties();
                SaveSettingsNow();
            }
        }
    }

    public bool IsPlaybackOnce
    {
        get => _selectedPlaybackMode == MacroPlaybackMode.Once;
        set
        {
            if (value) SelectedPlaybackMode = MacroPlaybackMode.Once;
        }
    }

    public bool IsPlaybackRepeatCount
    {
        get => _selectedPlaybackMode == MacroPlaybackMode.RepeatCount;
        set
        {
            if (value) SelectedPlaybackMode = MacroPlaybackMode.RepeatCount;
        }
    }

    public bool IsPlaybackLoop
    {
        get => _selectedPlaybackMode == MacroPlaybackMode.LoopUntilStopped;
        set
        {
            if (value) SelectedPlaybackMode = MacroPlaybackMode.LoopUntilStopped;
        }
    }

    public string MacroRepeatCountText
    {
        get => _macroRepeatCountText;
        set
        {
            if (SetField(ref _macroRepeatCountText, value))
            {
                NotifyStatusProperties();
                ScheduleDebouncedSave();
            }
        }
    }

    public bool RecordMouseInMacros
    {
        get => _recordMouseInMacros;
        set
        {
            if (SetField(ref _recordMouseInMacros, value))
            {
                if (_macroRecorder.IsRecording)
                {
                    _mouseHook.SetRecordingActive(value);
                }

                SaveSettingsNow();
            }
        }
    }

    public bool ReplayMouseAtRecordedPosition
    {
        get => _replayMouseAtRecordedPosition;
        set
        {
            if (SetField(ref _replayMouseAtRecordedPosition, value))
            {
                SaveSettingsNow();
            }
        }
    }

    #endregion

    #region Runtime Status

    public bool IsRunning => _spamEngine.IsRunning || _mouseSpamEngine.IsRunning || _macroPlayback.IsPlaying;
    public bool IsPausedForFocus => _spamEngine.IsPausedForFocus || _mouseSpamEngine.IsPausedForFocus || _macroPlayback.IsPausedForFocus;

    public RuntimeStatusKind StatusKind
    {
        get
        {
            if (_macroRecorder.IsRecording)
            {
                return RuntimeStatusKind.Recording;
            }

            if (_spamEngine.IsRunning)
            {
                return _spamEngine.IsPausedForFocus ? RuntimeStatusKind.WaitingForWindow : RuntimeStatusKind.Running;
            }

            if (_mouseSpamEngine.IsRunning)
            {
                return _mouseSpamEngine.IsPausedForFocus ? RuntimeStatusKind.WaitingForWindow : RuntimeStatusKind.Running;
            }

            if (_macroPlayback.IsPlaying)
            {
                return _macroPlayback.IsPausedForFocus ? RuntimeStatusKind.WaitingForWindow : RuntimeStatusKind.Running;
            }

            return RuntimeStatusKind.Stopped;
        }
    }

    public string StatusLabel => StatusKind switch
    {
        RuntimeStatusKind.Recording => "RECORDING",
        RuntimeStatusKind.Running => "RUNNING",
        RuntimeStatusKind.WaitingForWindow => "WAITING FOR WINDOW",
        _ => "STOPPED"
    };

    public string StatusSubtext
    {
        get
        {
            if (_macroRecorder.IsRecording)
            {
                return $"Recording inputs… press {_triggerHotkey.DisplayName} or Stop Recording when done";
            }

            if (_spamEngine.IsRunning)
            {
                return _spamEngine.IsPausedForFocus
                    ? PausedWindowMessage("Spammer")
                    : $"Spamming '{_targetKey.DisplayName}' every {EffectiveRangeSummary}";
            }

            if (_mouseSpamEngine.IsRunning)
            {
                return _mouseSpamEngine.IsPausedForFocus
                    ? PausedWindowMessage("Mouse clicker")
                    : $"Clicking '{_selectedMouseButtonOption.DisplayName}' every {MouseEffectiveRangeSummary}";
            }

            if (_macroPlayback.IsPlaying)
            {
                if (_macroPlayback.IsPausedForFocus)
                {
                    return PausedWindowMessage("Macro");
                }

                var macroName = _selectedMacro?.Name ?? "macro";
                return _playbackTotalIterations.HasValue
                    ? $"Playing '{macroName}' (pass {_playbackIteration}/{_playbackTotalIterations})"
                    : $"Looping '{macroName}' (pass {_playbackIteration})";
            }

            return _activeMode switch
            {
                AppWorkMode.MouseClicker => $"Mouse ready ({_selectedMouseButtonOption.DisplayName}) — press {_triggerHotkey.DisplayName} to start",
                AppWorkMode.MacroRecorder => _selectedMacro is not null
                    ? $"Macro ready: '{_selectedMacro.Name}' — press {_triggerHotkey.DisplayName} to play"
                    : "Record or select a macro below, then press Start",
                _ => $"Ready — press {_triggerHotkey.DisplayName} anytime to start"
            };
        }
    }

    private string PausedWindowMessage(string prefix) => _selectedWindow is not null
        ? $"{prefix} paused until '{_selectedWindow.ProcessName}' is focused"
        : "No target window selected — choose a window below";

    public string ToggleButtonText
    {
        get
        {
            if (_macroRecorder.IsRecording)
            {
                return $"Stop Rec ({_triggerHotkey.DisplayName})";
            }

            if (IsRunning)
            {
                return $"Stop ({_triggerHotkey.DisplayName})";
            }

            return _activeMode == AppWorkMode.MacroRecorder
                ? $"Play ({_triggerHotkey.DisplayName})"
                : $"Start ({_triggerHotkey.DisplayName})";
        }
    }

    public string FooterHintText =>
        $"Start/Stop: {_triggerHotkey.DisplayName}  •  Emergency Stop: {_emergencyStopHotkey.DisplayName}";

    public long PressCount
    {
        get => _pressCount;
        private set
        {
            if (SetField(ref _pressCount, value))
            {
                OnPropertyChanged(nameof(ActivityCounterLabel));
            }
        }
    }

    public long MouseClickCount
    {
        get => _mouseClickCount;
        private set
        {
            if (SetField(ref _mouseClickCount, value))
            {
                OnPropertyChanged(nameof(ActivityCounterLabel));
            }
        }
    }

    public string ActivityCounterLabel
    {
        get
        {
            if (_macroRecorder.IsRecording)
            {
                return $"{_recordingPressCount} inputs recorded";
            }

            if (_macroPlayback.IsPlaying)
            {
                return _playbackTotalIterations.HasValue
                    ? $"Pass {_playbackIteration}/{_playbackTotalIterations}"
                    : $"Pass {_playbackIteration}";
            }

            return _activeMode switch
            {
                AppWorkMode.MouseClicker => $"{_mouseClickCount:N0} clicks",
                AppWorkMode.MacroRecorder when _selectedMacro is not null => _selectedMacro.Summary,
                AppWorkMode.MacroRecorder => "0 macros selected",
                _ => $"{_pressCount:N0} presses"
            };
        }
    }

    public string? ValidationMessage
    {
        get => _validationMessage;
        private set
        {
            if (SetField(ref _validationMessage, value))
            {
                OnPropertyChanged(nameof(HasValidationMessage));
            }
        }
    }

    public bool HasValidationMessage => !string.IsNullOrWhiteSpace(_validationMessage);

    #endregion

    public void RefreshOpenWindows()
    {
        var previousHandle = _selectedWindow?.Handle;
        var preferredProcess = _selectedWindow?.ProcessName ?? _savedTargetWindowProcessName;
        var windows = _windowFocusService.GetOpenWindows();

        OpenWindows.Clear();
        foreach (var w in windows)
        {
            OpenWindows.Add(w);
        }

        WindowInfo? match = null;
        if (previousHandle is not null)
        {
            match = OpenWindows.FirstOrDefault(w => w.Handle == previousHandle);
        }

        if (match is null && !string.IsNullOrWhiteSpace(preferredProcess))
        {
            match = OpenWindows.FirstOrDefault(w =>
                string.Equals(w.ProcessName, preferredProcess, StringComparison.OrdinalIgnoreCase));
        }

        if (match is not null)
        {
            SelectedWindow = match;
        }
        else if (previousHandle is not null)
        {
            SelectedWindow = null;
        }
    }

    private void SwitchMode(AppWorkMode targetMode)
    {
        if (_activeMode == targetMode)
        {
            return;
        }

        StopAllActiveOperations();
        ValidationMessage = null;
        ActiveMode = targetMode;
    }

    private void LoadInitialSettings()
    {
        _isHydrating = true;
        try
        {
            var settings = _settingsStore.Load();

            TargetKey = settings.TargetKey ?? KeyBindingFactory.DefaultTargetKey;
            TriggerHotkey = settings.TriggerHotkey ?? KeyBindingFactory.DefaultTriggerHotkey;
            EmergencyStopHotkey = settings.EmergencyStopHotkey ?? KeyBindingFactory.DefaultEmergencyStopHotkey;

            MinutesText = settings.Minutes.ToString();
            SecondsText = settings.Seconds.ToString();
            MillisecondsText = settings.Milliseconds.ToString();
            RandomOffsetEnabled = settings.RandomOffsetEnabled;
            RandomOffsetMsText = settings.RandomOffsetMs.ToString();

            SelectedMouseButtonOption = MouseButtonLabels.All.FirstOrDefault(o => o.Button == settings.MouseButton)
                ?? MouseButtonLabels.All[0];
            SelectedMouseClickType = settings.MouseClickType;
            MouseMinutesText = settings.MouseMinutes.ToString();
            MouseSecondsText = settings.MouseSeconds.ToString();
            MouseMillisecondsText = settings.MouseMilliseconds.ToString();
            MouseRandomOffsetEnabled = settings.MouseRandomOffsetEnabled;
            MouseRandomOffsetMsText = settings.MouseRandomOffsetMs.ToString();
            MouseUseFixedPosition = settings.MouseUseFixedPosition;
            MouseFixedXText = settings.MouseFixedX.ToString();
            MouseFixedYText = settings.MouseFixedY.ToString();

            OnlyWhenWindowFocused = settings.OnlyWhenWindowFocused;
            _savedTargetWindowProcessName = settings.LastTargetWindowProcessName;
            SoundOnToggle = settings.SoundOnToggle;
            MinimizeToTray = settings.MinimizeToTray;

            Favourites.Clear();
            foreach (var item in settings.Favourites)
            {
                Favourites.Add(item);
            }

            SavedMacros.Clear();
            foreach (var macro in settings.Macros)
            {
                SavedMacros.Add(macro);
            }

            SelectedPlaybackMode = settings.LastMacroPlaybackMode;
            MacroRepeatCountText = Math.Max(1, settings.LastMacroRepeatCount).ToString();
            RecordMouseInMacros = settings.RecordMouseInMacros;
            ReplayMouseAtRecordedPosition = settings.ReplayMouseAtRecordedPosition;

            if (!string.IsNullOrWhiteSpace(settings.LastSelectedMacroId))
            {
                SelectedMacro = SavedMacros.FirstOrDefault(m => m.Id == settings.LastSelectedMacroId);
            }

            if (SelectedMacro is null && SavedMacros.Count > 0)
            {
                SelectedMacro = SavedMacros[0];
            }

            NotifyFavouritesProperties();
            NotifyMacroCollectionProperties();
            NotifyStatusProperties();
        }
        finally
        {
            _isHydrating = false;
        }
    }

    private void BeginMousePositionPick()
    {
        StopAllActiveOperations();
        ValidationMessage = null;
        IsPickingMousePosition = true;

        _mouseHook.StartPositionPick((x, y) =>
        {
            IsPickingMousePosition = false;
            MouseFixedXText = x.ToString();
            MouseFixedYText = y.ToString();
            MouseUseFixedPosition = true;
            SaveSettingsNow();
        });
    }

    private void CancelMousePositionPick()
    {
        _mouseHook.CancelPositionPick();
        IsPickingMousePosition = false;
    }

    private void SaveKeyFavourite()
    {
        var item = FavouritePresetHelper.CreateKeyFavourite(_newFavouriteName, _targetKey);
        Favourites.Insert(0, item);
        NewFavouriteName = string.Empty;
        ValidationMessage = null;
        NotifyFavouritesProperties();
        SaveSettingsNow();
    }

    private void SavePresetFavourite()
    {
        var processName = _selectedWindow?.ProcessName ?? _savedTargetWindowProcessName;
        var item = FavouritePresetHelper.CreateSpamPresetFavourite(
            _newFavouriteName,
            _targetKey,
            ParseNonNegativeInt(_minutesText),
            ParseNonNegativeInt(_secondsText),
            ParseNonNegativeInt(_millisecondsText),
            _randomOffsetEnabled,
            ParseNonNegativeInt(_randomOffsetMsText),
            _onlyWhenWindowFocused,
            processName);

        Favourites.Insert(0, item);
        NewFavouriteName = string.Empty;
        ValidationMessage = null;
        NotifyFavouritesProperties();
        SaveSettingsNow();
    }

    private void SaveMousePresetFavourite()
    {
        var processName = _selectedWindow?.ProcessName ?? _savedTargetWindowProcessName;
        var item = FavouritePresetHelper.CreateMousePresetFavourite(
            _newFavouriteName,
            _selectedMouseButtonOption.Button,
            _selectedMouseClickType,
            _mouseUseFixedPosition,
            ParseSignedInt(_mouseFixedXText),
            ParseSignedInt(_mouseFixedYText),
            ParseNonNegativeInt(_mouseMinutesText),
            ParseNonNegativeInt(_mouseSecondsText),
            ParseNonNegativeInt(_mouseMillisecondsText),
            _mouseRandomOffsetEnabled,
            ParseNonNegativeInt(_mouseRandomOffsetMsText),
            _onlyWhenWindowFocused,
            processName);

        Favourites.Insert(0, item);
        NewFavouriteName = string.Empty;
        ValidationMessage = null;
        NotifyFavouritesProperties();
        SaveSettingsNow();
    }

    private void SaveMacroFavourite()
    {
        if (_selectedMacro is null)
        {
            ValidationMessage = "Select a saved macro first before adding it to Favourites.";
            return;
        }

        var repeatCount = Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText));
        var item = FavouritePresetHelper.CreateMacroFavourite(
            _newFavouriteName,
            _selectedMacro,
            _selectedPlaybackMode,
            repeatCount);

        Favourites.Insert(0, item);
        NewFavouriteName = string.Empty;
        ValidationMessage = null;
        NotifyFavouritesProperties();
        SaveSettingsNow();
    }

    private void LoadFavourite(FavouriteItem? item)
    {
        if (item is null)
        {
            return;
        }

        StopAllActiveOperations();

        if (item.Kind == FavouriteKind.Macro)
        {
            var targetMacro = SavedMacros.FirstOrDefault(m => m.Id == item.MacroId);
            if (targetMacro is null)
            {
                ValidationMessage = $"Macro for favourite '{item.Name}' no longer exists.";
                return;
            }

            _isHydrating = true;
            try
            {
                ValidationMessage = null;
                ActiveMode = AppWorkMode.MacroRecorder;
                SelectedMacro = targetMacro;
                SelectedPlaybackMode = item.MacroPlaybackMode ?? targetMacro.DefaultPlaybackMode;
                MacroRepeatCountText = Math.Max(1, item.MacroRepeatCount ?? targetMacro.DefaultRepeatCount).ToString();
            }
            finally
            {
                _isHydrating = false;
            }

            NotifyStatusProperties();
            SaveSettingsNow();
            return;
        }

        var (isValid, errorMessage) = FavouritePresetHelper.ValidateFavouriteLoad(
            item,
            _triggerHotkey,
            _emergencyStopHotkey);

        if (!isValid)
        {
            ValidationMessage = errorMessage;
            return;
        }

        _isHydrating = true;
        try
        {
            ValidationMessage = null;

            if (item.Kind == FavouriteKind.MousePreset)
            {
                ActiveMode = AppWorkMode.MouseClicker;
                SelectedMouseButtonOption = MouseButtonLabels.All.FirstOrDefault(o => o.Button == item.MouseButton)
                    ?? MouseButtonLabels.All[0];
                SelectedMouseClickType = item.MouseClickType ?? MouseClickType.Single;
                MouseUseFixedPosition = item.UseFixedMousePosition;
                MouseFixedXText = item.FixedMouseX.ToString();
                MouseFixedYText = item.FixedMouseY.ToString();
                MouseMinutesText = item.Minutes.ToString();
                MouseSecondsText = item.Seconds.ToString();
                MouseMillisecondsText = item.Milliseconds.ToString();
                MouseRandomOffsetEnabled = item.RandomOffsetEnabled;
                MouseRandomOffsetMsText = item.RandomOffsetMs.ToString();
                OnlyWhenWindowFocused = item.OnlyWhenWindowFocused;
                _savedTargetWindowProcessName = item.TargetWindowProcessName;
                ApplyMatchedWindow(item.TargetWindowProcessName);
            }
            else
            {
                ActiveMode = AppWorkMode.Spammer;
                TargetKey = item.TargetKey!;

                if (item.Kind == FavouriteKind.SpamPreset)
                {
                    MinutesText = item.Minutes.ToString();
                    SecondsText = item.Seconds.ToString();
                    MillisecondsText = item.Milliseconds.ToString();
                    RandomOffsetEnabled = item.RandomOffsetEnabled;
                    RandomOffsetMsText = item.RandomOffsetMs.ToString();
                    OnlyWhenWindowFocused = item.OnlyWhenWindowFocused;
                    _savedTargetWindowProcessName = item.TargetWindowProcessName;
                    ApplyMatchedWindow(item.TargetWindowProcessName);
                }
            }
        }
        finally
        {
            _isHydrating = false;
        }

        ValidateFocusSelection();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void ApplyMatchedWindow(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
        {
            return;
        }

        RefreshOpenWindows();
        SelectedWindow = OpenWindows.FirstOrDefault(w =>
            string.Equals(w.ProcessName, processName, StringComparison.OrdinalIgnoreCase));
    }

    private void DeleteFavourite(FavouriteItem? item)
    {
        if (item is null)
        {
            return;
        }

        if (Favourites.Remove(item))
        {
            NotifyFavouritesProperties();
            SaveSettingsNow();
        }
    }

    private void ToggleRecord()
    {
        if (IsCapturingAny)
        {
            CancelCapture();
        }

        if (IsPickingMousePosition)
        {
            CancelMousePositionPick();
        }

        if (_macroRecorder.IsRecording)
        {
            StopMacroRecording();
            if (_soundOnToggle)
            {
                _soundFeedback.PlayStopCue();
            }
            return;
        }

        StopAllActiveOperations();

        ValidationMessage = null;
        _draftEvents = null;
        _recordingPressCount = 0;
        _recordingDurationMs = 0;
        _macroRecorder.StartRecording();
        _keyboardHook.SetRecordingActive(true);
        _mouseHook.SetRecordingActive(_recordMouseInMacros);

        if (_soundOnToggle)
        {
            _soundFeedback.PlayStartCue();
        }

        NotifyRecordingProperties();
        NotifyStatusProperties();
    }

    private void StopMacroRecording()
    {
        _keyboardHook.SetRecordingActive(false);
        _mouseHook.SetRecordingActive(false);
        var events = _macroRecorder.StopRecording();

        if (events.Count == 0)
        {
            _draftEvents = null;
            ValidationMessage = "No inputs were recorded.";
        }
        else
        {
            _draftEvents = events;
            if (string.IsNullOrWhiteSpace(_newMacroName))
            {
                NewMacroName = $"Macro {SavedMacros.Count + 1}";
            }
        }

        NotifyRecordingProperties();
        NotifyStatusProperties();
    }

    private void SaveRecordedMacro()
    {
        if (_draftEvents is null || _draftEvents.Count == 0)
        {
            return;
        }

        var name = string.IsNullOrWhiteSpace(_newMacroName)
            ? $"Macro {SavedMacros.Count + 1}"
            : _newMacroName.Trim();

        var macro = new MacroDefinition
        {
            Id = Guid.NewGuid().ToString("N"),
            Name = name,
            Events = _draftEvents.ToList(),
            DefaultPlaybackMode = _selectedPlaybackMode,
            DefaultRepeatCount = Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText)),
            CreatedUtc = DateTime.UtcNow
        };

        SavedMacros.Insert(0, macro);
        SelectedMacro = macro;
        _draftEvents = null;
        NewMacroName = string.Empty;
        ValidationMessage = null;

        NotifyRecordingProperties();
        NotifyMacroCollectionProperties();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void DiscardRecordedDraft()
    {
        _draftEvents = null;
        NewMacroName = string.Empty;
        NotifyRecordingProperties();
    }

    private void RenameSelectedMacro()
    {
        if (_selectedMacro is null)
        {
            return;
        }

        var trimmed = _renameMacroName?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            ValidationMessage = "Macro name cannot be empty.";
            return;
        }

        ValidationMessage = null;
        _selectedMacro.Name = trimmed;

        foreach (var fav in Favourites.Where(f => f.Kind == FavouriteKind.Macro && f.MacroId == _selectedMacro.Id))
        {
            fav.Name = trimmed;
            fav.MacroSummary = _selectedMacro.Summary;
        }

        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void DeleteMacro(MacroDefinition? macro)
    {
        if (macro is null)
        {
            return;
        }

        if (_macroPlayback.IsPlaying && ReferenceEquals(_selectedMacro, macro))
        {
            _macroPlayback.Stop();
        }

        if (!SavedMacros.Remove(macro))
        {
            return;
        }

        var orphaned = Favourites.Where(f => f.Kind == FavouriteKind.Macro && f.MacroId == macro.Id).ToList();
        foreach (var fav in orphaned)
        {
            Favourites.Remove(fav);
        }

        if (ReferenceEquals(_selectedMacro, macro))
        {
            SelectedMacro = SavedMacros.FirstOrDefault();
        }

        NotifyMacroCollectionProperties();
        NotifyFavouritesProperties();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void OpenSettingsFolder()
    {
        try
        {
            var dir = Path.GetDirectoryName(_settingsStore.SettingsFilePath);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
                if (!File.Exists(_settingsStore.SettingsFilePath))
                {
                    SaveSettingsNow();
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{dir}\"",
                    UseShellExecute = true
                });
            }
        }
        catch
        {
            ValidationMessage = $"Settings file path: {_settingsStore.SettingsFilePath}";
        }
    }

    private void ToggleStartStop()
    {
        if (IsCapturingAny)
        {
            CancelCapture();
        }

        if (IsPickingMousePosition)
        {
            CancelMousePositionPick();
        }

        if (_macroRecorder.IsRecording)
        {
            StopMacroRecording();
            if (_soundOnToggle)
            {
                _soundFeedback.PlayStopCue();
            }
            return;
        }

        if (_spamEngine.IsRunning || _mouseSpamEngine.IsRunning || _macroPlayback.IsPlaying)
        {
            StopAllActiveOperations();
            if (_soundOnToggle)
            {
                _soundFeedback.PlayStopCue();
            }
            return;
        }

        if (_onlyWhenWindowFocused && _selectedWindow is null)
        {
            ValidationMessage = "Select a target window or uncheck 'Only send when selected window is focused'.";
            return;
        }

        if (_activeMode == AppWorkMode.MacroRecorder)
        {
            if (_selectedMacro is null)
            {
                ValidationMessage = "Record and save a macro (or select one) before playing back.";
                return;
            }

            ValidationMessage = null;
            var repeatCount = Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText));
            var playbackConfig = new MacroPlaybackConfig(
                _selectedMacro,
                _selectedPlaybackMode,
                repeatCount,
                _onlyWhenWindowFocused,
                _selectedWindow,
                _replayMouseAtRecordedPosition);

            _macroPlayback.Start(playbackConfig);
            if (_soundOnToggle)
            {
                _soundFeedback.PlayStartCue();
            }
            return;
        }

        if (_activeMode == AppWorkMode.MouseClicker)
        {
            ValidationMessage = null;
            _mouseSpamEngine.Start(BuildMouseSpamConfig());
            if (_soundOnToggle)
            {
                _soundFeedback.PlayStartCue();
            }
            return;
        }

        ValidationMessage = null;
        _spamEngine.Start(BuildSpamConfig());
        if (_soundOnToggle)
        {
            _soundFeedback.PlayStartCue();
        }
    }

    private void ExecuteEmergencyStop()
    {
        if (IsCapturingAny)
        {
            CancelCapture();
        }

        if (IsPickingMousePosition)
        {
            CancelMousePositionPick();
        }

        var wasActive = IsRunning || _macroRecorder.IsRecording;
        StopAllActiveOperations(isEmergency: true);

        if (wasActive && _soundOnToggle)
        {
            _soundFeedback.PlayEmergencyStopCue();
        }
    }

    private void StopAllActiveOperations(bool isEmergency = false)
    {
        if (IsPickingMousePosition)
        {
            CancelMousePositionPick();
        }

        if (_macroRecorder.IsRecording)
        {
            StopMacroRecording();
        }

        if (_spamEngine.IsRunning || isEmergency)
        {
            _spamEngine.Stop(isEmergency);
        }

        if (_mouseSpamEngine.IsRunning || isEmergency)
        {
            _mouseSpamEngine.Stop(isEmergency);
        }

        if (_macroPlayback.IsPlaying || isEmergency)
        {
            _macroPlayback.Stop(isEmergency);
        }
    }

    private void BeginCapture(KeyAssignmentRole role)
    {
        StopAllActiveOperations();

        ValidationMessage = null;
        _activeCaptureRole = role;
        NotifyCaptureProperties();

        _keyboardHook.StartCapture(captured => HandleCapturedKey(role, captured));
    }

    private void CancelCapture()
    {
        _keyboardHook.CancelCapture();
        _activeCaptureRole = null;
        NotifyCaptureProperties();
    }

    private void HandleCapturedKey(KeyAssignmentRole role, KeyBinding captured)
    {
        _activeCaptureRole = null;
        NotifyCaptureProperties();

        var (isValid, errorMessage) = KeyConflictValidator.ValidateCandidate(
            role,
            captured,
            _targetKey,
            _triggerHotkey,
            _emergencyStopHotkey);

        if (!isValid)
        {
            ValidationMessage = errorMessage;
            return;
        }

        ValidationMessage = null;

        switch (role)
        {
            case KeyAssignmentRole.TargetKey:
                TargetKey = captured;
                break;
            case KeyAssignmentRole.TriggerHotkey:
                TriggerHotkey = captured;
                _keyboardHook.UpdateHotkeys(_triggerHotkey, _emergencyStopHotkey);
                break;
            case KeyAssignmentRole.EmergencyStopHotkey:
                EmergencyStopHotkey = captured;
                _keyboardHook.UpdateHotkeys(_triggerHotkey, _emergencyStopHotkey);
                break;
        }

        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void OnPhysicalKeyEvent(KeyBinding key, bool isKeyDown, long timestampTicks)
    {
        _macroRecorder.RecordPhysicalKey(key, isKeyDown, timestampTicks);
    }

    private void OnPhysicalMouseEvent(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks)
    {
        _macroRecorder.RecordPhysicalMouse(button, isDown, x, y, timestampTicks);
    }

    private void OnTriggerHotkeyPressed()
    {
        ToggleStartStop();
    }

    private void OnEmergencyStopHotkeyPressed()
    {
        ExecuteEmergencyStop();
    }

    private void OnEngineStateChanged()
    {
        _dispatcher.BeginInvoke(NotifyStatusProperties);
    }

    private void OnEnginePressCountChanged(long count)
    {
        _dispatcher.BeginInvoke(() => PressCount = count);
    }

    private void OnMouseClickCountChanged(long count)
    {
        _dispatcher.BeginInvoke(() => MouseClickCount = count);
    }

    private void OnMacroRecorderStateChanged()
    {
        _dispatcher.BeginInvoke(() =>
        {
            NotifyRecordingProperties();
            NotifyStatusProperties();
        });
    }

    private void OnMacroRecorderProgressChanged(int pressCount, long totalDurationMs)
    {
        _dispatcher.BeginInvoke(() =>
        {
            _recordingPressCount = pressCount;
            _recordingDurationMs = totalDurationMs;
            OnPropertyChanged(nameof(RecordingStatusText));
            OnPropertyChanged(nameof(ActivityCounterLabel));
        });
    }

    private void OnMacroPlaybackStateChanged()
    {
        _dispatcher.BeginInvoke(NotifyStatusProperties);
    }

    private void OnMacroPlaybackIterationChanged(int currentIteration, int? totalIterations)
    {
        _dispatcher.BeginInvoke(() =>
        {
            _playbackIteration = currentIteration;
            _playbackTotalIterations = totalIterations;
            NotifyStatusProperties();
        });
    }

    private void OnIntervalChanged(bool immediateSave = false)
    {
        OnPropertyChanged(nameof(EffectiveIntervalMs));
        OnPropertyChanged(nameof(IsClampedToMinimum));
        OnPropertyChanged(nameof(EffectiveIntervalSummary));
        OnPropertyChanged(nameof(EffectiveRangeSummary));
        PushLiveConfigIfRunning();
        NotifyStatusProperties();

        if (immediateSave)
        {
            SaveSettingsNow();
        }
        else
        {
            ScheduleDebouncedSave();
        }
    }

    private void OnMouseIntervalChanged(bool immediateSave = false)
    {
        OnPropertyChanged(nameof(MouseEffectiveIntervalMs));
        OnPropertyChanged(nameof(IsMouseClampedToMinimum));
        OnPropertyChanged(nameof(MouseEffectiveIntervalSummary));
        OnPropertyChanged(nameof(MouseEffectiveRangeSummary));
        PushLiveMouseConfigIfRunning();
        NotifyStatusProperties();

        if (immediateSave)
        {
            SaveSettingsNow();
        }
        else
        {
            ScheduleDebouncedSave();
        }
    }

    private void ScheduleDebouncedSave()
    {
        if (_isHydrating || _disposed)
        {
            return;
        }

        _hasPendingSave = true;
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void OnSaveDebounceTick(object? sender, EventArgs e)
    {
        _saveDebounceTimer.Stop();
        if (_hasPendingSave)
        {
            SaveSettingsNow();
        }
    }

    private void SaveSettingsNow()
    {
        if (_isHydrating || _disposed)
        {
            return;
        }

        _saveDebounceTimer.Stop();
        _hasPendingSave = false;

        try
        {
            var snapshot = BuildAppSettingsSnapshot();
            _settingsStore.Save(snapshot);
        }
        catch
        {
            // Do not crash input loop if disk write fails transiently.
        }
    }

    private AppSettings BuildAppSettingsSnapshot() => new()
    {
        SchemaVersion = 1,
        TargetKey = _targetKey,
        Minutes = ParseNonNegativeInt(_minutesText),
        Seconds = ParseNonNegativeInt(_secondsText),
        Milliseconds = ParseNonNegativeInt(_millisecondsText),
        RandomOffsetEnabled = _randomOffsetEnabled,
        RandomOffsetMs = ParseNonNegativeInt(_randomOffsetMsText),
        MouseButton = _selectedMouseButtonOption.Button,
        MouseClickType = _selectedMouseClickType,
        MouseMinutes = ParseNonNegativeInt(_mouseMinutesText),
        MouseSeconds = ParseNonNegativeInt(_mouseSecondsText),
        MouseMilliseconds = ParseNonNegativeInt(_mouseMillisecondsText),
        MouseRandomOffsetEnabled = _mouseRandomOffsetEnabled,
        MouseRandomOffsetMs = ParseNonNegativeInt(_mouseRandomOffsetMsText),
        MouseUseFixedPosition = _mouseUseFixedPosition,
        MouseFixedX = ParseSignedInt(_mouseFixedXText),
        MouseFixedY = ParseSignedInt(_mouseFixedYText),
        TriggerHotkey = _triggerHotkey,
        EmergencyStopHotkey = _emergencyStopHotkey,
        OnlyWhenWindowFocused = _onlyWhenWindowFocused,
        LastTargetWindowProcessName = _selectedWindow?.ProcessName ?? _savedTargetWindowProcessName,
        SoundOnToggle = _soundOnToggle,
        MinimizeToTray = _minimizeToTray,
        Favourites = Favourites.ToList(),
        Macros = SavedMacros.ToList(),
        LastSelectedMacroId = _selectedMacro?.Id,
        LastMacroPlaybackMode = _selectedPlaybackMode,
        LastMacroRepeatCount = Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText)),
        RecordMouseInMacros = _recordMouseInMacros,
        ReplayMouseAtRecordedPosition = _replayMouseAtRecordedPosition
    };

    private void PushLiveConfigIfRunning()
    {
        if (_spamEngine.IsRunning)
        {
            _spamEngine.UpdateConfig(BuildSpamConfig());
        }
    }

    private void PushLiveMouseConfigIfRunning()
    {
        if (_mouseSpamEngine.IsRunning)
        {
            _mouseSpamEngine.UpdateConfig(BuildMouseSpamConfig());
        }
    }

    private SpamConfig BuildSpamConfig() => new(
        _targetKey,
        EffectiveIntervalMs,
        _randomOffsetEnabled,
        ParseNonNegativeInt(_randomOffsetMsText),
        _onlyWhenWindowFocused,
        _selectedWindow);

    private MouseSpamConfig BuildMouseSpamConfig() => new(
        _selectedMouseButtonOption.Button,
        _selectedMouseClickType,
        _mouseUseFixedPosition,
        ParseSignedInt(_mouseFixedXText),
        ParseSignedInt(_mouseFixedYText),
        MouseEffectiveIntervalMs,
        _mouseRandomOffsetEnabled,
        ParseNonNegativeInt(_mouseRandomOffsetMsText),
        _onlyWhenWindowFocused,
        _selectedWindow);

    private void ValidateFocusSelection()
    {
        if (_onlyWhenWindowFocused && _selectedWindow is null)
        {
            ValidationMessage = "Focus filter enabled: select a target window from the list.";
        }
        else if (ValidationMessage is not null &&
                 ValidationMessage.Contains("target window", StringComparison.OrdinalIgnoreCase))
        {
            ValidationMessage = null;
        }
    }

    private void NotifyCaptureProperties()
    {
        OnPropertyChanged(nameof(IsCapturingTargetKey));
        OnPropertyChanged(nameof(IsCapturingTrigger));
        OnPropertyChanged(nameof(IsCapturingEmergencyStop));
        OnPropertyChanged(nameof(IsCapturingAny));
        OnPropertyChanged(nameof(SetTargetKeyButtonText));
        OnPropertyChanged(nameof(RebindTriggerButtonText));
        OnPropertyChanged(nameof(RebindEmergencyButtonText));
    }

    private void NotifyStatusProperties()
    {
        OnPropertyChanged(nameof(IsRunning));
        OnPropertyChanged(nameof(IsPausedForFocus));
        OnPropertyChanged(nameof(StatusKind));
        OnPropertyChanged(nameof(StatusLabel));
        OnPropertyChanged(nameof(StatusSubtext));
        OnPropertyChanged(nameof(ToggleButtonText));
        OnPropertyChanged(nameof(ActivityCounterLabel));
    }

    private void NotifyFavouritesProperties()
    {
        OnPropertyChanged(nameof(HasFavourites));
        OnPropertyChanged(nameof(IsFavouritesEmpty));
        OnPropertyChanged(nameof(FavouritesCountLabel));
    }

    private void NotifyRecordingProperties()
    {
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(HasRecordedDraft));
        OnPropertyChanged(nameof(RecordButtonText));
        OnPropertyChanged(nameof(RecordingStatusText));
    }

    private void NotifyMacroCollectionProperties()
    {
        OnPropertyChanged(nameof(HasSavedMacros));
        OnPropertyChanged(nameof(IsSavedMacrosEmpty));
        OnPropertyChanged(nameof(SavedMacrosCountLabel));
    }

    private static int ParseNonNegativeInt(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        return int.TryParse(text.Trim(), out var value) ? Math.Max(0, value) : 0;
    }

    private static int ParseSignedInt(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        return int.TryParse(text.Trim(), out var value) ? value : 0;
    }

    private static string FormatDuration(int totalMs)
    {
        if (totalMs < 1000)
        {
            return $"{totalMs} ms";
        }

        var ts = TimeSpan.FromMilliseconds(totalMs);
        if (ts.TotalMinutes >= 1)
        {
            return $"{(int)ts.TotalMinutes}m {ts.Seconds}s {ts.Milliseconds}ms";
        }

        return ts.Milliseconds > 0
            ? $"{ts.Seconds}.{ts.Milliseconds:D3} s"
            : $"{ts.Seconds} s";
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
        {
            return false;
        }

        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _keyboardHook.SetRecordingActive(false);
        _mouseHook.SetRecordingActive(false);
        _mouseHook.CancelPositionPick();

        if (_macroRecorder.IsRecording)
        {
            _macroRecorder.StopRecording();
        }

        SaveSettingsNow();
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Tick -= OnSaveDebounceTick;

        _disposed = true;
        _spamEngine.StateChanged -= OnEngineStateChanged;
        _spamEngine.PressCountChanged -= OnEnginePressCountChanged;
        _mouseSpamEngine.StateChanged -= OnEngineStateChanged;
        _mouseSpamEngine.ClickCountChanged -= OnMouseClickCountChanged;
        _macroRecorder.StateChanged -= OnMacroRecorderStateChanged;
        _macroRecorder.ProgressChanged -= OnMacroRecorderProgressChanged;
        _macroPlayback.StateChanged -= OnMacroPlaybackStateChanged;
        _macroPlayback.IterationChanged -= OnMacroPlaybackIterationChanged;
        _keyboardHook.TriggerPressed -= OnTriggerHotkeyPressed;
        _keyboardHook.EmergencyStopPressed -= OnEmergencyStopHotkeyPressed;
        _keyboardHook.PhysicalKeyEvent -= OnPhysicalKeyEvent;
        _mouseHook.PhysicalMouseEvent -= OnPhysicalMouseEvent;

        _spamEngine.Dispose();
        _mouseSpamEngine.Dispose();
        _macroPlayback.Dispose();
        _keyboardHook.Dispose();
        _mouseHook.Dispose();
    }
}
