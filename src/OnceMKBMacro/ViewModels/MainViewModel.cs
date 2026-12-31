using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Windows.Threading;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.ViewModels;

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

public enum FavouriteFilterKind
{
    All,
    Keyboard,
    Mouse,
    Macro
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
    private readonly Func<ISpamEngineService>? _spamEngineFactory;
    private readonly Func<IMouseSpamEngineService>? _mouseSpamEngineFactory;
    private readonly Func<IMacroPlaybackService>? _macroPlaybackFactory;
    private readonly IInputSenderService? _inputSender;
    private readonly IGlobalKeyboardHookService _keyboardHook;
    private readonly IGlobalMouseHookService _mouseHook;
    private readonly IWindowFocusService _windowFocusService;
    private readonly ISoundFeedbackService _soundFeedback;
    private readonly ISettingsStoreService _settingsStore;
    private readonly IApplicationDetectionService _applicationDetection;
    private readonly IIconService _iconService;
    private readonly IProfileManagerService _profileManager;
    private readonly IPresetShareService _presetShareService;
    private readonly IThemeService _themeService;
    private readonly DispatcherTimer _saveDebounceTimer;

    private AppSection _activeSection = AppSection.General;
    private AppWorkMode _activeMode = AppWorkMode.Spammer;
    private PresetConfiguration _generalConfig = PresetConfiguration.CreateDefault();

    // Focused Apps & Profile state
    private DetectedAppInfo? _detectedApp;
    private string? _detectedAppIconFileName;
    private System.Windows.Media.ImageSource? _detectedAppIcon;
    private GameProfile? _activeProfile;
    private ProfilePlatformAssociation? _activeAssociation;
    private ProfileDisplayItem? _selectedProfileItem;
    private bool _showAllProfiles;
    private string? _profileMatchBannerText;
    private string _activeShareCodePreview = string.Empty;
    private string _activeShareCodeFull = string.Empty;
    private string _activeShareCodeStatus = "No active profile";
    private bool _isUpdatingProfileSelection;

    // Keyboard Spammer state
    private KeyBinding _targetKey;
    private string _minutesText = "0";
    private string _secondsText = "0";
    private string _millisecondsText = "100";
    private bool _randomOffsetEnabled;
    private string _randomOffsetMsText = "15";
    private bool _keyboardHoldMode;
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
    private KeyBinding? _recordToggleHotkey;
    private KeyBinding? _recordPauseHotkey;
    private bool _recordToggleHotkeyExplicitlyCleared;
    private bool _recordPauseHotkeyExplicitlyCleared;
    private KeyAssignmentRole? _activeCaptureRole;
    private bool _onlyWhenWindowFocused;
    private WindowInfo? _selectedWindow;
    private string? _savedTargetWindowProcessName;
    private bool _soundOnToggle = true;
    private bool _minimizeToTray = true;
    private readonly List<ThemeDefinition> _customThemes = new();
    private string _activeThemeId = ThemeService.DefaultThemeId;
    private ThemeDefinition? _selectedTheme;
    private bool _isUpdatingThemeSelection;

    // Favourites & Macros
    private string _newFavouriteName = string.Empty;
    private FavouriteFilterKind _activeFavouriteFilter = FavouriteFilterKind.All;
    private bool _isMultiSelectActive;
    private KeyBinding? _presetTriggerHotkey;
    private sealed class RunningFavouriteSlot
    {
        public required FavouriteItem Favourite { get; init; }
        public ISpamEngineService? SpamEngine { get; init; }
        public IMouseSpamEngineService? MouseEngine { get; init; }
        public IMacroPlaybackService? MacroEngine { get; init; }
        public bool OwnsEngineInstance { get; init; }
        public Action? StateChangedHandler { get; set; }
        public Action<long>? CountChangedHandler { get; set; }
        public Action<int, int?>? IterationChangedHandler { get; set; }
        public long LastCount { get; set; }
        public int LastIteration { get; set; }
        public int? LastTotalIterations { get; set; }

        public bool IsActive =>
            (SpamEngine?.IsRunning ?? false) ||
            (MouseEngine?.IsRunning ?? false) ||
            (MacroEngine?.IsPlaying ?? false);

        public bool IsPausedForFocus =>
            (SpamEngine?.IsPausedForFocus ?? false) ||
            (MouseEngine?.IsPausedForFocus ?? false) ||
            (MacroEngine?.IsPausedForFocus ?? false);
    }

    private readonly Dictionary<string, RunningFavouriteSlot> _runningFavourites = new();
    private bool _isResolvingOverlap;
    private FavouriteItem? _selectedFavourite;
    private SelectedPresetDetails? _selectedPresetDetails;
    private MacroDefinition? _selectedMacro;
    private IReadOnlyList<MacroEvent>? _draftEvents;
    private int _recordingPressCount;
    private long _recordingDurationMs;
    private string _newMacroName = string.Empty;
    private string _renameMacroName = string.Empty;
    private MacroPlaybackMode _selectedPlaybackMode = MacroPlaybackMode.Once;
    private string _macroRepeatCountText = "3";
    private double _macroPlaybackSpeed = 1.0;
    private string _macroPlaybackSpeedText = "1";
    private bool _recordMouseInMacros = true;
    private bool _replayMouseAtRecordedPosition;
    private MouseRecordMode _mouseRecordMode = MouseRecordMode.ActionsOnly;
    private MacroCoordinateMode _macroCoordinateMode = MacroCoordinateMode.ScreenAbsolute;
    private bool _recordingCountdownEnabled;
    private int _recordingCountdownSeconds;
    private bool _isRecordingCountdownActive;
    private string? _recordingReferenceWindowProcessName;
    private readonly DispatcherTimer _recordingCountdownTimer;
    private int _playbackIteration;
    private int? _playbackTotalIterations;

    private string? _validationMessage;
    private bool _isHydrating;
    private bool _hasPendingSave;
    private bool _disposed;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? OpenCreateProfileRequested;
    public event Action? OpenLinkExistingProfileRequested;
    public event Action? OpenEditProfileRequested;
    public event Action? OpenManageProfilesRequested;
    public event Action? OpenImportFromGeneralRequested;
    public event Action? OpenOnlineSuggestionsRequested;
    public event Action? OpenImportCodeRequested;
    public event Action<string, PresetShareEncodeResult>? ShareCodeCopied;
    public event Action<FavouriteItem>? EditFavouriteRequested;
    public event Action? RecordingStarted;
    public event Action? RecordingStopped;
    public event Action? RecordingOverlayStateChanged;
    public event Action<MacroDefinition>? EditSavedMacroRequested;
    public event Action<string, IReadOnlyList<MacroEvent>>? EditDraftMacroRequested;
    public Func<PresetOverlapConflict, PresetOverlapChoice?>? ResolvePresetOverlapRequested { get; set; }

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
        ISettingsStoreService settingsStore,
        IApplicationDetectionService? applicationDetection = null,
        IIconService? iconService = null,
        IProfileManagerService? profileManager = null,
        IPresetShareService? presetShareService = null,
        IThemeService? themeService = null,
        Func<ISpamEngineService>? spamEngineFactory = null,
        Func<IMouseSpamEngineService>? mouseSpamEngineFactory = null,
        Func<IMacroPlaybackService>? macroPlaybackFactory = null,
        IInputSenderService? inputSender = null)
    {
        _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
        _spamEngine = spamEngine ?? throw new ArgumentNullException(nameof(spamEngine));
        _mouseSpamEngine = mouseSpamEngine ?? throw new ArgumentNullException(nameof(mouseSpamEngine));
        _macroRecorder = macroRecorder ?? throw new ArgumentNullException(nameof(macroRecorder));
        _macroPlayback = macroPlayback ?? throw new ArgumentNullException(nameof(macroPlayback));
        _spamEngineFactory = spamEngineFactory;
        _mouseSpamEngineFactory = mouseSpamEngineFactory;
        _macroPlaybackFactory = macroPlaybackFactory;
        _inputSender = inputSender;
        _keyboardHook = keyboardHook ?? throw new ArgumentNullException(nameof(keyboardHook));
        _mouseHook = mouseHook ?? throw new ArgumentNullException(nameof(mouseHook));
        _windowFocusService = windowFocusService ?? throw new ArgumentNullException(nameof(windowFocusService));
        _soundFeedback = soundFeedback ?? throw new ArgumentNullException(nameof(soundFeedback));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _applicationDetection = applicationDetection ?? new ApplicationDetectionService(_dispatcher);
        _iconService = iconService ?? new IconService();
        _profileManager = profileManager ?? new ProfileManagerService();
        _presetShareService = presetShareService ?? new PresetShareService();
        _themeService = themeService ?? new ThemeService();

        _targetKey = KeyBindingFactory.DefaultTargetKey;
        _triggerHotkey = KeyBindingFactory.DefaultTriggerHotkey;
        _emergencyStopHotkey = KeyBindingFactory.DefaultEmergencyStopHotkey;
        _recordToggleHotkey = KeyBindingFactory.DefaultRecordToggleHotkey;
        _recordPauseHotkey = KeyBindingFactory.DefaultRecordPauseHotkey;
        _selectedMouseButtonOption = MouseButtonLabels.All[0];

        OpenWindows = new ObservableCollection<WindowInfo>();
        Favourites = new ObservableCollection<FavouriteItem>();
        FilteredFavourites = new ObservableCollection<FavouriteItem>();
        SavedMacros = new ObservableCollection<MacroDefinition>();
        RunningApps = new ObservableCollection<DetectedAppInfo>();
        AvailableProfiles = new ObservableCollection<ProfileDisplayItem>();
        AvailableThemes = new ObservableCollection<ThemeDefinition>();

        _saveDebounceTimer = new DispatcherTimer(DispatcherPriority.Background, _dispatcher)
        {
            Interval = TimeSpan.FromMilliseconds(250)
        };
        _saveDebounceTimer.Tick += OnSaveDebounceTick;

        _recordingCountdownTimer = new DispatcherTimer(DispatcherPriority.Normal, _dispatcher)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _recordingCountdownTimer.Tick += OnRecordingCountdownTick;

        SelectGeneralSectionCommand = new RelayCommand(() => SwitchSection(AppSection.General));
        SelectFocusedAppsSectionCommand = new RelayCommand(() => SwitchSection(AppSection.FocusedApps));

        SelectSpammerModeCommand = new RelayCommand(() => SwitchMode(AppWorkMode.Spammer));
        SelectMouseModeCommand = new RelayCommand(() => SwitchMode(AppWorkMode.MouseClicker));
        SelectMacroModeCommand = new RelayCommand(() => SwitchMode(AppWorkMode.MacroRecorder));

        RefreshDetectedAppCommand = new RelayCommand(RefreshDetectedAppAndWindows);
        SelectRunningAppCommand = new RelayCommand<DetectedAppInfo>(SelectRunningAppManually);
        CreateProfileCommand = new RelayCommand(() => OpenCreateProfileRequested?.Invoke());
        LinkExistingProfileCommand = new RelayCommand(() => OpenLinkExistingProfileRequested?.Invoke());
        EditSelectedProfileCommand = new RelayCommand(() =>
        {
            if (_activeProfile is not null) OpenEditProfileRequested?.Invoke();
        });
        OpenOnlineSuggestionsCommand = new RelayCommand(() => OpenOnlineSuggestionsRequested?.Invoke());
        OpenImportCodeCommand = new RelayCommand(() => OpenImportCodeRequested?.Invoke());
        CopyShareCodeCommand = new RelayCommand(CopyActiveShareCode);
        ForkActiveProfileCommand = new RelayCommand(ForkActiveProfile);
        SaveSessionProfilePermanentlyCommand = new RelayCommand(SaveActiveSessionProfilePermanently);
        DeleteSelectedProfileCommand = new RelayCommand(DeleteActiveProfile);
        OpenManageProfilesCommand = new RelayCommand(() => OpenManageProfilesRequested?.Invoke());
        OpenImportFromGeneralCommand = new RelayCommand(() => OpenImportFromGeneralRequested?.Invoke());

        ToggleStartStopCommand = new RelayCommand(ToggleStartStop);
        EmergencyStopCommand = new RelayCommand(ExecuteEmergencyStop);
        StartCaptureTargetKeyCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.TargetKey));
        StartCaptureTriggerCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.TriggerHotkey));
        StartCaptureEmergencyStopCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.EmergencyStopHotkey));
        StartCaptureRecordToggleCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.RecordToggleHotkey));
        StartCaptureRecordPauseCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.RecordPauseHotkey));
        ClearRecordToggleHotkeyCommand = new RelayCommand(ClearRecordToggleHotkey);
        ClearRecordPauseHotkeyCommand = new RelayCommand(ClearRecordPauseHotkey);
        StartCapturePresetTriggerCommand = new RelayCommand(() => BeginCapture(KeyAssignmentRole.PresetTriggerHotkey));
        ResetPresetTriggerCommand = new RelayCommand(ResetPresetTriggerHotkey);
        CancelCaptureCommand = new RelayCommand(CancelCapture);
        RefreshWindowsCommand = new RelayCommand(RefreshOpenWindows);

        ToggleMultiSelectCommand = new RelayCommand(() => IsMultiSelectActive = !IsMultiSelectActive);
        FilterAllFavouritesCommand = new RelayCommand(() => ActiveFavouriteFilter = FavouriteFilterKind.All);
        FilterKeyboardFavouritesCommand = new RelayCommand(() => ActiveFavouriteFilter = FavouriteFilterKind.Keyboard);
        FilterMouseFavouritesCommand = new RelayCommand(() => ActiveFavouriteFilter = FavouriteFilterKind.Mouse);
        FilterMacroFavouritesCommand = new RelayCommand(() => ActiveFavouriteFilter = FavouriteFilterKind.Macro);

        PickMousePositionCommand = new RelayCommand(BeginMousePositionPick);
        CancelMousePositionPickCommand = new RelayCommand(CancelMousePositionPick);

        SaveKeyFavouriteCommand = new RelayCommand(SaveKeyFavourite);
        SavePresetFavouriteCommand = new RelayCommand(SavePresetFavourite);
        SaveMousePresetFavouriteCommand = new RelayCommand(SaveMousePresetFavourite);
        SaveMacroFavouriteCommand = new RelayCommand(SaveMacroFavourite);
        LoadFavouriteCommand = new RelayCommand<FavouriteItem>(LoadFavourite);
        EditFavouriteCommand = new RelayCommand<FavouriteItem>(item =>
        {
            if (item is not null) EditFavouriteRequested?.Invoke(item);
        });
        DeleteFavouriteCommand = new RelayCommand<FavouriteItem>(DeleteFavourite);
        OpenSettingsFolderCommand = new RelayCommand(OpenSettingsFolder);

        ToggleRecordCommand = new RelayCommand(ToggleRecord);
        TogglePauseRecordingCommand = new RelayCommand(TogglePauseRecording);
        SetPlaybackSpeedCommand = new RelayCommand<string>(ApplyPlaybackSpeedPreset);
        SaveRecordedMacroCommand = new RelayCommand(SaveRecordedMacro);
        DiscardRecordedDraftCommand = new RelayCommand(DiscardRecordedDraft);
        EditRecordedDraftCommand = new RelayCommand(() =>
        {
            if (_draftEvents is { Count: > 0 })
            {
                var name = string.IsNullOrWhiteSpace(_newMacroName) ? $"Macro {SavedMacros.Count + 1}" : _newMacroName.Trim();
                EditDraftMacroRequested?.Invoke(name, _draftEvents.ToList());
            }
        });
        EditSelectedMacroCommand = new RelayCommand(() =>
        {
            if (_selectedMacro is not null)
            {
                EditSavedMacroRequested?.Invoke(_selectedMacro);
            }
        });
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
        _keyboardHook.RecordTogglePressed += OnRecordToggleHotkeyPressed;
        _keyboardHook.RecordPausePressed += OnRecordPauseHotkeyPressed;
        _keyboardHook.CustomHotkeyPressed += OnCustomHotkeyPressed;
        _keyboardHook.PhysicalKeyEvent += OnPhysicalKeyEvent;
        _keyboardHook.UpdateHotkeys(_triggerHotkey, _emergencyStopHotkey);
        _keyboardHook.UpdateRecordingHotkeys(_recordToggleHotkey, _recordPauseHotkey);
        SyncCustomHotkeysToHook();
        _keyboardHook.Install();

        _mouseHook.PhysicalMouseEvent += OnPhysicalMouseEvent;
        _mouseHook.PhysicalMouseMoveEvent += OnPhysicalMouseMoveEvent;
        _mouseHook.PhysicalMouseWheelEvent += OnPhysicalMouseWheelEvent;

        _applicationDetection.ForegroundAppChanged += OnForegroundAppChanged;
        _applicationDetection.Start();
        if (_applicationDetection.CurrentExternalApp is not null)
        {
            ApplyDetectedApp(_applicationDetection.CurrentExternalApp, allowAutoSelect: false);
        }

        RefreshRunningApps();
        RefreshOpenWindows();
        PrivilegeLabel = AdminHelper.IsRunningAsAdministrator() ? "Administrator" : "Standard";
        IsAdministrator = AdminHelper.IsRunningAsAdministrator();
    }

    public ObservableCollection<WindowInfo> OpenWindows { get; }
    public ObservableCollection<FavouriteItem> Favourites { get; }
    public ObservableCollection<FavouriteItem> FilteredFavourites { get; }
    public ObservableCollection<MacroDefinition> SavedMacros { get; }
    public ObservableCollection<DetectedAppInfo> RunningApps { get; }
    public ObservableCollection<ProfileDisplayItem> AvailableProfiles { get; }
    public IReadOnlyList<MouseButtonOption> AvailableMouseButtons => MouseButtonLabels.All;

    public RelayCommand SelectGeneralSectionCommand { get; }
    public RelayCommand SelectFocusedAppsSectionCommand { get; }
    public RelayCommand RefreshDetectedAppCommand { get; }
    public RelayCommand<DetectedAppInfo> SelectRunningAppCommand { get; }
    public RelayCommand CreateProfileCommand { get; }
    public RelayCommand LinkExistingProfileCommand { get; }
    public RelayCommand EditSelectedProfileCommand { get; }
    public RelayCommand OpenOnlineSuggestionsCommand { get; }
    public RelayCommand OpenImportCodeCommand { get; }
    public RelayCommand CopyShareCodeCommand { get; }
    public RelayCommand ForkActiveProfileCommand { get; }
    public RelayCommand SaveSessionProfilePermanentlyCommand { get; }
    public RelayCommand DeleteSelectedProfileCommand { get; }
    public RelayCommand OpenManageProfilesCommand { get; }
    public RelayCommand OpenImportFromGeneralCommand { get; }

    public RelayCommand SelectSpammerModeCommand { get; }
    public RelayCommand SelectMouseModeCommand { get; }
    public RelayCommand SelectMacroModeCommand { get; }
    public RelayCommand ToggleStartStopCommand { get; }
    public RelayCommand EmergencyStopCommand { get; }
    public RelayCommand StartCaptureTargetKeyCommand { get; }
    public RelayCommand StartCaptureTriggerCommand { get; }
    public RelayCommand StartCaptureEmergencyStopCommand { get; }
    public RelayCommand StartCaptureRecordToggleCommand { get; }
    public RelayCommand StartCaptureRecordPauseCommand { get; }
    public RelayCommand ClearRecordToggleHotkeyCommand { get; }
    public RelayCommand ClearRecordPauseHotkeyCommand { get; }
    public RelayCommand StartCapturePresetTriggerCommand { get; }
    public RelayCommand ResetPresetTriggerCommand { get; }
    public RelayCommand CancelCaptureCommand { get; }
    public RelayCommand ToggleMultiSelectCommand { get; }
    public RelayCommand FilterAllFavouritesCommand { get; }
    public RelayCommand FilterKeyboardFavouritesCommand { get; }
    public RelayCommand FilterMouseFavouritesCommand { get; }
    public RelayCommand FilterMacroFavouritesCommand { get; }
    public RelayCommand RefreshWindowsCommand { get; }
    public RelayCommand PickMousePositionCommand { get; }
    public RelayCommand CancelMousePositionPickCommand { get; }

    public RelayCommand SaveKeyFavouriteCommand { get; }
    public RelayCommand SavePresetFavouriteCommand { get; }
    public RelayCommand SaveMousePresetFavouriteCommand { get; }
    public RelayCommand SaveMacroFavouriteCommand { get; }
    public RelayCommand<FavouriteItem> LoadFavouriteCommand { get; }
    public RelayCommand<FavouriteItem> EditFavouriteCommand { get; }
    public RelayCommand<FavouriteItem> DeleteFavouriteCommand { get; }
    public RelayCommand OpenSettingsFolderCommand { get; }

    public RelayCommand ToggleRecordCommand { get; }
    public RelayCommand TogglePauseRecordingCommand { get; }
    public RelayCommand<string> SetPlaybackSpeedCommand { get; }
    public RelayCommand SaveRecordedMacroCommand { get; }
    public RelayCommand DiscardRecordedDraftCommand { get; }
    public RelayCommand EditRecordedDraftCommand { get; }
    public RelayCommand EditSelectedMacroCommand { get; }
    public RelayCommand RenameSelectedMacroCommand { get; }
    public RelayCommand<MacroDefinition> DeleteMacroCommand { get; }

    public bool IsAdministrator { get; }
    public bool IsStandardMode => !IsAdministrator;
    public string PrivilegeLabel { get; }
    public string SettingsFilePath => _settingsStore.SettingsFilePath;

    public void PrepareForRelaunch()
    {
        EmergencyStopCommand.Execute(null);
        SaveSettingsNow();
    }

    public AppSection ActiveSection
    {
        get => _activeSection;
        private set
        {
            if (SetField(ref _activeSection, value))
            {
                OnPropertyChanged(nameof(IsGeneralSection));
                OnPropertyChanged(nameof(IsFocusedAppsSection));
                OnPropertyChanged(nameof(IsProfileWorkspaceVisible));
                OnPropertyChanged(nameof(HasSelectedProfile));
                OnPropertyChanged(nameof(ActiveProfileContextText));
                OnPropertyChanged(nameof(HasActiveProfileContext));
                NotifyStatusProperties();
            }
        }
    }

    public bool IsGeneralSection => _activeSection == AppSection.General;
    public bool IsFocusedAppsSection => _activeSection == AppSection.FocusedApps;
    public bool HasSelectedProfile => _activeProfile is not null;
    public bool IsProfileWorkspaceVisible => IsGeneralSection || HasSelectedProfile;

    public string ActiveProfileContextText => IsFocusedAppsSection && _activeProfile is not null
        ? $"Profile: {_activeProfile.Name}{(_activeProfile.IsSessionOnly ? " (Session Only)" : string.Empty)}"
        : string.Empty;

    public bool HasActiveProfileContext => !string.IsNullOrWhiteSpace(ActiveProfileContextText);

    public DetectedAppInfo? DetectedApp
    {
        get => _detectedApp;
        private set
        {
            if (SetField(ref _detectedApp, value))
            {
                OnPropertyChanged(nameof(HasDetectedApp));
                OnPropertyChanged(nameof(DetectedAppName));
                OnPropertyChanged(nameof(DetectedAppSubtitle));
                OnPropertyChanged(nameof(IsDetectedAppMultiGame));
                OnPropertyChanged(nameof(DetectedAppOpenStatusText));
            }
        }
    }

    public bool HasDetectedApp => _detectedApp is not null;
    public string DetectedAppName => _detectedApp?.DisplayName ?? "No external window detected yet";
    public bool IsDetectedAppMultiGame => _detectedApp?.IsMultiGamePlatform ?? false;

    public string DetectedAppSubtitle
    {
        get
        {
            if (_detectedApp is null)
            {
                return "Switch to an app/game or pick one from the running apps list.";
            }

            var title = string.IsNullOrWhiteSpace(_detectedApp.WindowTitle)
                ? "No window title"
                : _detectedApp.WindowTitle;
            var status = _detectedApp.IsWindowOpen ? string.Empty : " • Window closed";
            return $"{_detectedApp.ExecutableName} — {title}{status}";
        }
    }

    public string DetectedAppOpenStatusText => _detectedApp is { IsWindowOpen: false }
        ? "Last window closed"
        : string.Empty;

    public System.Windows.Media.ImageSource? DetectedAppIcon
    {
        get => _detectedAppIcon;
        private set => SetField(ref _detectedAppIcon, value);
    }

    public bool ShowAllProfiles
    {
        get => _showAllProfiles;
        set
        {
            if (SetField(ref _showAllProfiles, value))
            {
                RefreshAvailableProfiles(autoSelectUnique: false);
            }
        }
    }

    public ProfileDisplayItem? SelectedProfileItem
    {
        get => _selectedProfileItem;
        set
        {
            if (SetField(ref _selectedProfileItem, value) && !_isUpdatingProfileSelection)
            {
                ActivateProfileItem(value);
            }
        }
    }

    public string? ProfileMatchBannerText
    {
        get => _profileMatchBannerText;
        private set
        {
            if (SetField(ref _profileMatchBannerText, value))
            {
                OnPropertyChanged(nameof(HasProfileMatchBanner));
            }
        }
    }

    public bool HasProfileMatchBanner => !string.IsNullOrWhiteSpace(_profileMatchBannerText);
    public bool IsSelectedProfileSessionOnly => _activeProfile?.IsSessionOnly ?? false;
    public bool IsSelectedProfileShared => _activeProfile is not null && _profileManager.GetLinkedPlatformCount(_activeProfile.Id) > 1;
    public bool CanShareActiveProfile => _activeProfile is not null;
    public string? ActiveProfileNotes => _activeProfile?.Notes;
    public bool HasActiveProfileNotes => IsFocusedAppsSection && !string.IsNullOrWhiteSpace(_activeProfile?.Notes);

    public string ActiveShareCodePreview
    {
        get => _activeShareCodePreview;
        private set => SetField(ref _activeShareCodePreview, value);
    }

    public string ActiveShareCodeStatus
    {
        get => _activeShareCodeStatus;
        private set => SetField(ref _activeShareCodeStatus, value);
    }

    public GameProfile? ActiveProfile => _activeProfile;
    public ProfilePlatformAssociation? ActiveAssociation => _activeAssociation;
    public PlatformDefinition? ActiveDetectedPlatform => _detectedApp is null ? null : FindExistingPlatform(_detectedApp);
    public string? DetectedAppIconFileName => _detectedAppIconFileName;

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
                OnPropertyChanged(nameof(ShowKeyboardOrMousePresetDetails));
                OnPropertyChanged(nameof(ShowMacroSequenceDetails));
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

    public bool KeyboardHoldMode
    {
        get => _keyboardHoldMode;
        set
        {
            if (SetField(ref _keyboardHoldMode, value))
            {
                OnPropertyChanged(nameof(IsKeyboardRepeatMode));
                OnPropertyChanged(nameof(IsKeyboardHoldMode));
                PushLiveConfigIfRunning();
                NotifyStatusProperties();
                SaveSettingsNow();
            }
        }
    }

    public bool IsKeyboardRepeatMode
    {
        get => !_keyboardHoldMode;
        set
        {
            if (value) KeyboardHoldMode = false;
        }
    }

    public bool IsKeyboardHoldMode
    {
        get => _keyboardHoldMode;
        set
        {
            if (value) KeyboardHoldMode = true;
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
                OnPropertyChanged(nameof(IsMouseHoldClick));
                OnPropertyChanged(nameof(IsMouseIntervalEnabled));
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

    public bool IsMouseHoldClick
    {
        get => _selectedMouseClickType == MouseClickType.Hold;
        set
        {
            if (value) SelectedMouseClickType = MouseClickType.Hold;
        }
    }

    public bool IsMouseIntervalEnabled => _selectedMouseClickType != MouseClickType.Hold;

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
                OnPropertyChanged(nameof(PresetTriggerHotkeyDisplay));
                OnPropertyChanged(nameof(ToggleButtonText));
                OnPropertyChanged(nameof(FooterHintText));
                OnPropertyChanged(nameof(RecordingStatusText));
            }
        }
    }

    public string TriggerHotkeyDisplay => _triggerHotkey.DisplayName;

    public KeyBinding? PresetTriggerHotkey
    {
        get => _presetTriggerHotkey;
        private set
        {
            if (SetField(ref _presetTriggerHotkey, value))
            {
                OnPropertyChanged(nameof(PresetTriggerHotkeyDisplay));
                OnPropertyChanged(nameof(HasCustomPresetTriggerHotkey));
                OnPropertyChanged(nameof(PresetTriggerStatusHint));
                OnPropertyChanged(nameof(ToggleButtonText));
            }
        }
    }

    public string PresetTriggerHotkeyDisplay => _presetTriggerHotkey?.DisplayName ?? _triggerHotkey.DisplayName;
    public bool HasCustomPresetTriggerHotkey => _presetTriggerHotkey is not null;
    public string PresetTriggerStatusHint => HasCustomPresetTriggerHotkey ? "Custom" : "Global default";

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

    public KeyBinding? RecordToggleHotkey
    {
        get => _recordToggleHotkey;
        private set
        {
            if (SetField(ref _recordToggleHotkey, value))
            {
                OnPropertyChanged(nameof(RecordToggleHotkeyDisplay));
                OnPropertyChanged(nameof(HasRecordToggleHotkey));
                OnPropertyChanged(nameof(RecordingOverlayHotkeyHint));
                OnPropertyChanged(nameof(RecordingStatusText));
            }
        }
    }

    public string RecordToggleHotkeyDisplay => _recordToggleHotkey?.DisplayName ?? "None";
    public bool HasRecordToggleHotkey => _recordToggleHotkey is not null;

    public KeyBinding? RecordPauseHotkey
    {
        get => _recordPauseHotkey;
        private set
        {
            if (SetField(ref _recordPauseHotkey, value))
            {
                OnPropertyChanged(nameof(RecordPauseHotkeyDisplay));
                OnPropertyChanged(nameof(HasRecordPauseHotkey));
                OnPropertyChanged(nameof(RecordingOverlayHotkeyHint));
            }
        }
    }

    public string RecordPauseHotkeyDisplay => _recordPauseHotkey?.DisplayName ?? "None";
    public bool HasRecordPauseHotkey => _recordPauseHotkey is not null;

    public bool IsCapturingTargetKey => _activeCaptureRole == KeyAssignmentRole.TargetKey;
    public bool IsCapturingTrigger => _activeCaptureRole == KeyAssignmentRole.TriggerHotkey;
    public bool IsCapturingEmergencyStop => _activeCaptureRole == KeyAssignmentRole.EmergencyStopHotkey;
    public bool IsCapturingRecordToggle => _activeCaptureRole == KeyAssignmentRole.RecordToggleHotkey;
    public bool IsCapturingRecordPause => _activeCaptureRole == KeyAssignmentRole.RecordPauseHotkey;
    public bool IsCapturingPresetTrigger => _activeCaptureRole == KeyAssignmentRole.PresetTriggerHotkey;
    public bool IsCapturingAny => _activeCaptureRole is not null;

    public string SetTargetKeyButtonText => IsCapturingTargetKey ? "Press any key…" : "Set Key";
    public string RebindTriggerButtonText => IsCapturingTrigger ? "Press any key…" : "Rebind";
    public string RebindEmergencyButtonText => IsCapturingEmergencyStop ? "Press any key…" : "Rebind";
    public string RebindRecordToggleButtonText => IsCapturingRecordToggle ? "Press any key…" : "Rebind";
    public string RebindRecordPauseButtonText => IsCapturingRecordPause ? "Press any key…" : "Rebind";
    public string SetPresetTriggerButtonText => IsCapturingPresetTrigger ? "Press key…" : "Set";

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

    public IThemeService ThemeServiceInstance => _themeService;

    public ObservableCollection<ThemeDefinition> AvailableThemes { get; }

    public string ActiveThemeId => _activeThemeId;

    public ThemeDefinition? SelectedTheme
    {
        get => _selectedTheme;
        set
        {
            if (value is null || _isUpdatingThemeSelection)
            {
                return;
            }

            if (string.Equals(_selectedTheme?.Id, value.Id, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _selectedTheme = value;
            _activeThemeId = value.Id;
            OnPropertyChanged();
            OnPropertyChanged(nameof(ActiveThemeId));
            OnPropertyChanged(nameof(CanEditOrDeleteSelectedTheme));
            _themeService.ApplyThemeToApplication(value);
            SaveSettingsNow();
        }
    }

    public bool CanEditOrDeleteSelectedTheme => _selectedTheme is not null && !_selectedTheme.IsBuiltIn;

    public void SaveCustomTheme(ThemeDefinition theme, bool activate = true)
    {
        ArgumentNullException.ThrowIfNull(theme);
        if (string.IsNullOrWhiteSpace(theme.Name))
        {
            return;
        }

        var sanitized = theme.Clone();
        sanitized.IsBuiltIn = false;
        sanitized.Name = sanitized.Name.Trim();
        if (sanitized.Name.Length > 60)
        {
            sanitized.Name = sanitized.Name[..60].Trim();
        }

        if (string.IsNullOrWhiteSpace(sanitized.Id) || ThemeService.IsBuiltInThemeId(sanitized.Id))
        {
            sanitized.Id = $"custom-{Guid.NewGuid():N}";
        }

        sanitized.Palette = (sanitized.Palette ?? new ThemePalette()).Sanitized(ThemeService.GetDefaultPalette());
        sanitized.UpdatedUtc = DateTime.UtcNow;

        var existingIdx = _customThemes.FindIndex(t => string.Equals(t.Id, sanitized.Id, StringComparison.OrdinalIgnoreCase));
        if (existingIdx >= 0)
        {
            sanitized.CreatedUtc = _customThemes[existingIdx].CreatedUtc;
            _customThemes[existingIdx] = sanitized;
        }
        else
        {
            sanitized.CreatedUtc = DateTime.UtcNow;
            _customThemes.Add(sanitized);
        }

        if (activate)
        {
            _activeThemeId = sanitized.Id;
        }

        RebuildAvailableThemes(_activeThemeId);
        var resolved = _themeService.ResolveTheme(_activeThemeId, _customThemes);
        _themeService.ApplyThemeToApplication(resolved);
        SaveSettingsNow();
    }

    public bool DeleteSelectedCustomTheme()
    {
        if (_selectedTheme is null || _selectedTheme.IsBuiltIn)
        {
            return false;
        }

        var targetId = _selectedTheme.Id;
        var removed = _customThemes.RemoveAll(t => string.Equals(t.Id, targetId, StringComparison.OrdinalIgnoreCase));
        if (removed == 0)
        {
            return false;
        }

        _activeThemeId = ThemeService.DefaultThemeId;
        RebuildAvailableThemes(_activeThemeId);
        var resolved = _themeService.ResolveTheme(_activeThemeId, _customThemes);
        _themeService.ApplyThemeToApplication(resolved);
        SaveSettingsNow();
        return true;
    }

    public void PreviewTheme(ThemeDefinition theme)
    {
        ArgumentNullException.ThrowIfNull(theme);
        _themeService.ApplyThemeToApplication(theme);
    }

    public void RestoreActiveTheme()
    {
        var resolved = _themeService.ResolveTheme(_activeThemeId, _customThemes);
        _themeService.ApplyThemeToApplication(resolved);
    }

    private void RebuildAvailableThemes(string desiredActiveId)
    {
        _isUpdatingThemeSelection = true;
        try
        {
            AvailableThemes.Clear();
            foreach (var builtIn in _themeService.GetBuiltInThemes())
            {
                AvailableThemes.Add(builtIn);
            }

            foreach (var custom in _customThemes)
            {
                AvailableThemes.Add(custom.Clone());
            }

            var match = AvailableThemes.FirstOrDefault(
                            t => string.Equals(t.Id, desiredActiveId, StringComparison.OrdinalIgnoreCase))
                        ?? AvailableThemes.FirstOrDefault(
                            t => string.Equals(t.Id, ThemeService.DefaultThemeId, StringComparison.OrdinalIgnoreCase))
                        ?? AvailableThemes.FirstOrDefault();

            _selectedTheme = match;
            _activeThemeId = match?.Id ?? ThemeService.DefaultThemeId;
            OnPropertyChanged(nameof(SelectedTheme));
            OnPropertyChanged(nameof(ActiveThemeId));
            OnPropertyChanged(nameof(CanEditOrDeleteSelectedTheme));
        }
        finally
        {
            _isUpdatingThemeSelection = false;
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
    public bool IsFilteredFavouritesEmpty => !IsFavouritesEmpty && FilteredFavourites.Count == 0;
    public string FavouritesCountLabel => Favourites.Count == 1 ? "1 saved" : $"{Favourites.Count} saved";

    public FavouriteFilterKind ActiveFavouriteFilter
    {
        get => _activeFavouriteFilter;
        set
        {
            if (SetField(ref _activeFavouriteFilter, value))
            {
                RefreshFilteredFavourites();
                OnPropertyChanged(nameof(IsFilterAll));
                OnPropertyChanged(nameof(IsFilterKeyboard));
                OnPropertyChanged(nameof(IsFilterMouse));
                OnPropertyChanged(nameof(IsFilterMacro));
                OnPropertyChanged(nameof(IsFilteredFavouritesEmpty));
                OnPropertyChanged(nameof(FavouritesFilterEmptyMessage));
            }
        }
    }

    public bool IsFilterAll => _activeFavouriteFilter == FavouriteFilterKind.All;
    public bool IsFilterKeyboard => _activeFavouriteFilter == FavouriteFilterKind.Keyboard;
    public bool IsFilterMouse => _activeFavouriteFilter == FavouriteFilterKind.Mouse;
    public bool IsFilterMacro => _activeFavouriteFilter == FavouriteFilterKind.Macro;

    public string FavouritesFilterEmptyMessage => _activeFavouriteFilter switch
    {
        FavouriteFilterKind.Keyboard => "No keyboard presets saved yet.",
        FavouriteFilterKind.Mouse => "No mouse presets saved yet.",
        FavouriteFilterKind.Macro => "No macros saved yet.",
        _ => "No favourites saved yet."
    };

    public bool IsMultiSelectActive
    {
        get => _isMultiSelectActive;
        set
        {
            if (SetField(ref _isMultiSelectActive, value))
            {
                if (!value)
                {
                    CollapseMultiSelectionToSingle();
                }

                NotifyMultiSelectProperties();
                SyncCustomHotkeysToHook();
                NotifyStatusProperties();
            }
        }
    }

    public int ActiveFavouritesCount => Favourites.Count(f => f.IsSelected);

    public string MultiSelectButtonText => IsMultiSelectActive
        ? (ActiveFavouritesCount > 0 ? $"Multi ({ActiveFavouritesCount})" : "Multi: ON")
        : "Multi-Active";

    public FavouriteItem? SelectedFavourite
    {
        get => _selectedFavourite;
        private set
        {
            if (ReferenceEquals(_selectedFavourite, value))
            {
                if (!_isMultiSelectActive && value is not null)
                {
                    value.IsSelected = true;
                }

                return;
            }

            if (!_isMultiSelectActive)
            {
                foreach (var fav in Favourites)
                {
                    if (!ReferenceEquals(fav, value))
                    {
                        fav.IsSelected = false;
                    }
                }
            }

            _selectedFavourite = value;
            if (_selectedFavourite is not null)
            {
                _selectedFavourite.IsSelected = true;
            }

            OnPropertyChanged();
            NotifyMultiSelectProperties();
        }
    }

    public SelectedPresetDetails? SelectedPresetDetails
    {
        get => _selectedPresetDetails;
        private set
        {
            if (SetField(ref _selectedPresetDetails, value))
            {
                OnPropertyChanged(nameof(HasSelectedPresetDetails));
                OnPropertyChanged(nameof(ShowKeyboardOrMousePresetDetails));
                OnPropertyChanged(nameof(ShowMacroSequenceDetails));
            }
        }
    }

    public bool HasSelectedPresetDetails => _selectedPresetDetails is not null;

    public bool ShowKeyboardOrMousePresetDetails => _selectedPresetDetails is not null &&
        ((IsSpammerMode && _selectedPresetDetails.Kind is FavouriteKind.KeyOnly or FavouriteKind.SpamPreset) ||
         (IsMouseMode && _selectedPresetDetails.Kind == FavouriteKind.MousePreset));

    public bool ShowMacroSequenceDetails => IsMacroMode && _selectedPresetDetails is { Kind: FavouriteKind.Macro };

    public bool IsRecording => _macroRecorder.IsRecording || _isRecordingCountdownActive;
    public bool IsRecordingPaused => _macroRecorder.IsRecording && _macroRecorder.IsPaused;
    public bool IsRecordingCountdownActive => _isRecordingCountdownActive;
    public int RecordingCountdownSeconds => _recordingCountdownSeconds;
    public bool CanPauseRecording => _macroRecorder.IsRecording && !_isRecordingCountdownActive;
    public bool IsRecordingWarningState => IsRecordingPaused || _isRecordingCountdownActive;
    public string PauseResumeButtonText => IsRecordingPaused ? "Resume" : "Pause";
    public bool HasRecordedDraft => !IsRecording && _draftEvents is not null && _draftEvents.Count > 0;
    public string RecordButtonText => IsRecording ? "Stop Recording" : "Record Macro";

    public string RecordingOverlayStatusText
    {
        get
        {
            if (_isRecordingCountdownActive)
            {
                return $"STARTING IN {_recordingCountdownSeconds}…";
            }

            if (IsRecordingPaused)
            {
                return "PAUSED";
            }

            return "RECORDING";
        }
    }

    public string RecordingOverlayModeBadge
    {
        get
        {
            if (!_recordMouseInMacros)
            {
                return "Keys Only";
            }

            var mode = _mouseRecordMode == MouseRecordMode.ExactPath ? "Exact Path" : "Actions";
            return _macroCoordinateMode == MacroCoordinateMode.WindowRelative
                ? $"{mode} • Win Rel"
                : mode;
        }
    }

    public string RecordingOverlayHotkeyHint
    {
        get
        {
            var parts = new List<string>();
            if (_recordPauseHotkey is not null)
            {
                parts.Add($"{_recordPauseHotkey.DisplayName} pause");
            }
            parts.Add(_recordToggleHotkey is not null
                ? $"{_triggerHotkey.DisplayName}/{_recordToggleHotkey.DisplayName} stop"
                : $"{_triggerHotkey.DisplayName} stop");
            parts.Add($"{_emergencyStopHotkey.DisplayName} abort");
            return string.Join(" • ", parts);
        }
    }

    public string RecordingOverlayCounterText
    {
        get
        {
            if (_isRecordingCountdownActive)
            {
                return "Get ready…";
            }

            var p = _recordingPressCount == 1 ? "1 action" : $"{_recordingPressCount} actions";
            return $"{p} • {MacroDefinition.FormatDuration(_recordingDurationMs)}";
        }
    }

    public string RecordingStatusText
    {
        get
        {
            if (_isRecordingCountdownActive)
            {
                return $"Starting recording in {_recordingCountdownSeconds}…";
            }

            if (IsRecordingPaused)
            {
                var p = _recordingPressCount == 1 ? "1 action" : $"{_recordingPressCount} actions";
                return $"Paused — {p} ({MacroDefinition.FormatDuration(_recordingDurationMs)}). Press Resume or {_recordPauseHotkeyDisplayOrFallback()}.";
            }

            if (_macroRecorder.IsRecording)
            {
                var p = _recordingPressCount == 1 ? "1 action" : $"{_recordingPressCount} actions";
                return $"Recording… {p} ({MacroDefinition.FormatDuration(_recordingDurationMs)})";
            }

            if (HasRecordedDraft)
            {
                var actionCount = _draftEvents!.Count(e => e.Action is MacroKeyAction.Down or MacroKeyAction.ScrollVertical or MacroKeyAction.ScrollHorizontal);
                var p = actionCount == 1 ? "1 action" : $"{actionCount} actions";
                var ms = _draftEvents!.Sum(e => Math.Max(0, e.DelayFromPreviousMs));
                return $"Draft ready: {p} ({MacroDefinition.FormatDuration(ms)})";
            }

            var stopHint = _recordToggleHotkey is not null
                ? $"{_triggerHotkey.DisplayName} or {_recordToggleHotkey.DisplayName}"
                : _triggerHotkey.DisplayName;
            return $"Press Record, perform actions, then stop ({stopHint} stops recording; {_emergencyStopHotkey.DisplayName} aborts playback).";
        }
    }

    private string _recordPauseHotkeyDisplayOrFallback()
        => _recordPauseHotkey?.DisplayName ?? "Pause";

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
                if (!_isHydrating)
                {
                    RefreshSelectedMacroDetailsIfApplicable();
                }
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
                RefreshSelectedMacroDetailsIfApplicable();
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
                RefreshSelectedMacroDetailsIfApplicable();
                NotifyStatusProperties();
                ScheduleDebouncedSave();
            }
        }
    }

    public double MacroPlaybackSpeed
    {
        get => _macroPlaybackSpeed;
        set
        {
            var clamped = MacroDefinition.ClampPlaybackSpeed(value);
            if (SetField(ref _macroPlaybackSpeed, clamped))
            {
                _macroPlaybackSpeedText = clamped.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
                OnPropertyChanged(nameof(MacroPlaybackSpeedText));
                OnPropertyChanged(nameof(MacroPlaybackSpeedSummary));
                OnPropertyChanged(nameof(IsSpeedHalf));
                OnPropertyChanged(nameof(IsSpeedNormal));
                OnPropertyChanged(nameof(IsSpeedOneHalf));
                OnPropertyChanged(nameof(IsSpeedDouble));
                RefreshSelectedMacroDetailsIfApplicable();
                NotifyStatusProperties();
                SaveSettingsNow();
            }
        }
    }

    public string MacroPlaybackSpeedText
    {
        get => _macroPlaybackSpeedText;
        set
        {
            if (SetField(ref _macroPlaybackSpeedText, value) && !_isHydrating)
            {
                if (double.TryParse(value?.Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed) &&
                    parsed > 0)
                {
                    var clamped = MacroDefinition.ClampPlaybackSpeed(parsed);
                    if (Math.Abs(_macroPlaybackSpeed - clamped) > 0.001)
                    {
                        _macroPlaybackSpeed = clamped;
                        OnPropertyChanged(nameof(MacroPlaybackSpeed));
                        OnPropertyChanged(nameof(MacroPlaybackSpeedSummary));
                        OnPropertyChanged(nameof(IsSpeedHalf));
                        OnPropertyChanged(nameof(IsSpeedNormal));
                        OnPropertyChanged(nameof(IsSpeedOneHalf));
                        OnPropertyChanged(nameof(IsSpeedDouble));
                        RefreshSelectedMacroDetailsIfApplicable();
                        ScheduleDebouncedSave();
                    }
                }
            }
        }
    }

    public string MacroPlaybackSpeedSummary => $"{_macroPlaybackSpeed:0.##}×";
    public bool IsSpeedHalf => Math.Abs(_macroPlaybackSpeed - 0.5) < 0.01;
    public bool IsSpeedNormal => Math.Abs(_macroPlaybackSpeed - 1.0) < 0.01;
    public bool IsSpeedOneHalf => Math.Abs(_macroPlaybackSpeed - 1.5) < 0.01;
    public bool IsSpeedDouble => Math.Abs(_macroPlaybackSpeed - 2.0) < 0.01;

    public bool RecordMouseInMacros
    {
        get => _recordMouseInMacros;
        set
        {
            if (SetField(ref _recordMouseInMacros, value))
            {
                if (_macroRecorder.IsRecording)
                {
                    _mouseHook.SetTrackMouseMove(value && _mouseRecordMode == MouseRecordMode.ExactPath);
                    _mouseHook.SetRecordingActive(value);
                }

                OnPropertyChanged(nameof(RecordingOverlayModeBadge));
                SaveSettingsNow();
            }
        }
    }

    public MouseRecordMode MouseRecordMode
    {
        get => _mouseRecordMode;
        set
        {
            if (SetField(ref _mouseRecordMode, value))
            {
                OnPropertyChanged(nameof(IsMouseActionsOnly));
                OnPropertyChanged(nameof(IsMouseExactPath));
                OnPropertyChanged(nameof(RecordingOverlayModeBadge));
                if (_macroRecorder.IsRecording)
                {
                    _mouseHook.SetTrackMouseMove(_recordMouseInMacros && value == MouseRecordMode.ExactPath);
                }

                SaveSettingsNow();
            }
        }
    }

    public bool IsMouseActionsOnly
    {
        get => _mouseRecordMode == MouseRecordMode.ActionsOnly;
        set
        {
            if (value) MouseRecordMode = MouseRecordMode.ActionsOnly;
        }
    }

    public bool IsMouseExactPath
    {
        get => _mouseRecordMode == MouseRecordMode.ExactPath;
        set
        {
            if (value) MouseRecordMode = MouseRecordMode.ExactPath;
        }
    }

    public MacroCoordinateMode MacroCoordinateMode
    {
        get => _macroCoordinateMode;
        set
        {
            if (SetField(ref _macroCoordinateMode, value))
            {
                OnPropertyChanged(nameof(IsCoordScreenAbsolute));
                OnPropertyChanged(nameof(IsCoordWindowRelative));
                OnPropertyChanged(nameof(RecordingOverlayModeBadge));
                SaveSettingsNow();
            }
        }
    }

    public bool IsCoordScreenAbsolute
    {
        get => _macroCoordinateMode == MacroCoordinateMode.ScreenAbsolute;
        set
        {
            if (value) MacroCoordinateMode = MacroCoordinateMode.ScreenAbsolute;
        }
    }

    public bool IsCoordWindowRelative
    {
        get => _macroCoordinateMode == MacroCoordinateMode.WindowRelative;
        set
        {
            if (value) MacroCoordinateMode = MacroCoordinateMode.WindowRelative;
        }
    }

    public bool RecordingCountdownEnabled
    {
        get => _recordingCountdownEnabled;
        set
        {
            if (SetField(ref _recordingCountdownEnabled, value))
            {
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
                RefreshSelectedMacroDetailsIfApplicable();
                SaveSettingsNow();
            }
        }
    }

    #endregion

    #region Runtime Status

    public bool IsRunning =>
        _runningFavourites.Count > 0 ||
        _spamEngine.IsRunning ||
        _mouseSpamEngine.IsRunning ||
        _macroPlayback.IsPlaying;

    public bool IsPausedForFocus =>
        _runningFavourites.Values.Any(s => s.IsPausedForFocus) ||
        _spamEngine.IsPausedForFocus ||
        _mouseSpamEngine.IsPausedForFocus ||
        _macroPlayback.IsPausedForFocus;

    public RuntimeStatusKind StatusKind
    {
        get
        {
            if (_macroRecorder.IsRecording)
            {
                return RuntimeStatusKind.Recording;
            }

            if (_runningFavourites.Count > 0)
            {
                var activeSlots = _runningFavourites.Values.Where(s => s.IsActive).ToList();
                if (activeSlots.Count > 0)
                {
                    return activeSlots.All(s => s.IsPausedForFocus)
                        ? RuntimeStatusKind.WaitingForWindow
                        : RuntimeStatusKind.Running;
                }
            }

            var anyPrimaryRunning = _spamEngine.IsRunning || _mouseSpamEngine.IsRunning || _macroPlayback.IsPlaying;
            if (anyPrimaryRunning)
            {
                var allPaused =
                    (!_spamEngine.IsRunning || _spamEngine.IsPausedForFocus) &&
                    (!_mouseSpamEngine.IsRunning || _mouseSpamEngine.IsPausedForFocus) &&
                    (!_macroPlayback.IsPlaying || _macroPlayback.IsPausedForFocus);
                return allPaused ? RuntimeStatusKind.WaitingForWindow : RuntimeStatusKind.Running;
            }

            return RuntimeStatusKind.Stopped;
        }
    }

    public string StatusLabel => _isRecordingCountdownActive
        ? "STARTING"
        : IsRecordingPaused
            ? "PAUSED"
            : StatusKind switch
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
            if (_isRecordingCountdownActive)
            {
                return $"Recording starts in {_recordingCountdownSeconds}… press {_emergencyStopHotkey.DisplayName} or Stop to cancel";
            }

            if (IsRecordingPaused)
            {
                return $"Recording paused — press Resume or {_recordPauseHotkeyDisplayOrFallback()} to continue";
            }

            if (_macroRecorder.IsRecording)
            {
                var stopKey = _recordToggleHotkey is not null
                    ? $"{_triggerHotkey.DisplayName}/{_recordToggleHotkey.DisplayName}"
                    : _triggerHotkey.DisplayName;
                return $"Recording actions… press {stopKey} or Stop Recording when done";
            }

            var activeSlots = _runningFavourites.Values.Where(s => s.IsActive).ToList();
            if (activeSlots.Count > 1)
            {
                var previewNames = activeSlots.Take(3).Select(s => s.Favourite.Name).ToList();
                var suffix = activeSlots.Count > 3 ? $", +{activeSlots.Count - 3} more" : string.Empty;
                return $"{activeSlots.Count} presets running ({string.Join(", ", previewNames)}{suffix}) — press {_emergencyStopHotkey.DisplayName} for Emergency Stop";
            }

            if (activeSlots.Count == 1)
            {
                var slot = activeSlots[0];
                var fav = slot.Favourite;
                var stopKey = fav.CustomTriggerHotkey?.DisplayName ?? _triggerHotkey.DisplayName;

                if (slot.IsPausedForFocus)
                {
                    var label = fav.Kind switch
                    {
                        FavouriteKind.MousePreset => fav.MouseClickType == MouseClickType.Hold ? "Mouse hold" : "Mouse clicker",
                        FavouriteKind.Macro => "Macro",
                        _ => fav.HoldKey ? "Key hold" : "Spammer"
                    };
                    return PausedWindowMessage(label);
                }

                if (fav.Kind is FavouriteKind.KeyOnly or FavouriteKind.SpamPreset)
                {
                    var keyLabel = fav.TargetKey?.DisplayName ?? _targetKey.DisplayName;
                    var isHold = fav.Kind == FavouriteKind.KeyOnly ? _keyboardHoldMode : fav.HoldKey;
                    if (isHold)
                    {
                        return $"[{fav.Name}] Holding '{keyLabel}' down — press {stopKey} to release";
                    }

                    var (minMs, maxMs) = fav.Kind == FavouriteKind.KeyOnly
                        ? IntervalCalculator.CalculateEffectiveRange(
                            EffectiveIntervalMs, _randomOffsetEnabled, ParseNonNegativeInt(_randomOffsetMsText))
                        : IntervalCalculator.CalculateEffectiveRange(
                            IntervalCalculator.CalculateEffectiveIntervalMs(fav.Minutes, fav.Seconds, fav.Milliseconds),
                            fav.RandomOffsetEnabled,
                            fav.RandomOffsetMs);
                    var range = minMs == maxMs ? FormatDuration(minMs) : $"{FormatDuration(minMs)} – {FormatDuration(maxMs)}";
                    return $"[{fav.Name}] Spamming '{keyLabel}' every {range}";
                }

                if (fav.Kind == FavouriteKind.MousePreset)
                {
                    var btnLabel = MouseButtonLabels.GetDisplayName(fav.MouseButton ?? MouseButtonKind.Left);
                    if (fav.MouseClickType == MouseClickType.Hold)
                    {
                        return $"[{fav.Name}] Holding '{btnLabel}' down — press {stopKey} to release";
                    }

                    var (minMs, maxMs) = IntervalCalculator.CalculateEffectiveRange(
                        IntervalCalculator.CalculateEffectiveIntervalMs(fav.Minutes, fav.Seconds, fav.Milliseconds),
                        fav.RandomOffsetEnabled,
                        fav.RandomOffsetMs);
                    var range = minMs == maxMs ? FormatDuration(minMs) : $"{FormatDuration(minMs)} – {FormatDuration(maxMs)}";
                    return $"[{fav.Name}] Clicking '{btnLabel}' every {range}";
                }

                if (fav.Kind == FavouriteKind.Macro)
                {
                    return slot.LastTotalIterations.HasValue
                        ? $"Playing '{fav.Name}' (pass {slot.LastIteration}/{slot.LastTotalIterations})"
                        : $"Looping '{fav.Name}' (pass {slot.LastIteration})";
                }
            }

            var runningEngines = new List<string>();
            if (_spamEngine.IsRunning) runningEngines.Add("Keyboard");
            if (_mouseSpamEngine.IsRunning) runningEngines.Add("Mouse");
            if (_macroPlayback.IsPlaying) runningEngines.Add("Macro");

            if (runningEngines.Count > 1)
            {
                return $"Multiple presets running ({string.Join(" + ", runningEngines)}) — press {_emergencyStopHotkey.DisplayName} for Emergency Stop";
            }

            if (_spamEngine.IsRunning)
            {
                if (_spamEngine.IsPausedForFocus)
                {
                    return PausedWindowMessage(_keyboardHoldMode ? "Key hold" : "Spammer");
                }

                return _keyboardHoldMode
                    ? $"Holding '{_targetKey.DisplayName}' down — press {PresetTriggerHotkeyDisplay} to release"
                    : $"Spamming '{_targetKey.DisplayName}' every {EffectiveRangeSummary}";
            }

            if (_mouseSpamEngine.IsRunning)
            {
                if (_mouseSpamEngine.IsPausedForFocus)
                {
                    return PausedWindowMessage(_selectedMouseClickType == MouseClickType.Hold ? "Mouse hold" : "Mouse clicker");
                }

                return _selectedMouseClickType == MouseClickType.Hold
                    ? $"Holding '{_selectedMouseButtonOption.DisplayName}' down — press {PresetTriggerHotkeyDisplay} to release"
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

            var activeTrigger = PresetTriggerHotkeyDisplay;
            return _activeMode switch
            {
                AppWorkMode.MouseClicker => _selectedMouseClickType == MouseClickType.Hold
                    ? $"Hold ready ({_selectedMouseButtonOption.DisplayName}) — press {activeTrigger} to hold"
                    : $"Mouse ready ({_selectedMouseButtonOption.DisplayName}) — press {activeTrigger} to start",
                AppWorkMode.MacroRecorder => _selectedMacro is not null
                    ? $"Macro ready: '{_selectedMacro.Name}' — press {activeTrigger} to play"
                    : "Record or select a macro below, then press Start",
                _ => _keyboardHoldMode
                    ? $"Hold ready ('{_targetKey.DisplayName}') — press {activeTrigger} to hold"
                    : $"Ready — press {activeTrigger} anytime to start"
            };
        }
    }

    private string PausedWindowMessage(string prefix)
    {
        var resolved = ResolveTargetWindowForExecution();
        if (resolved is null)
        {
            return "No target window selected — choose a window below";
        }

        return string.IsNullOrWhiteSpace(resolved.RequiredTitleContains)
            ? $"{prefix} paused until '{resolved.ProcessName}' is focused"
            : $"{prefix} paused until '{resolved.ProcessName}' (\"{resolved.RequiredTitleContains}\") is focused";
    }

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
                return _runningFavourites.Count > 1
                    ? $"Stop All ({_triggerHotkey.DisplayName})"
                    : $"Stop ({_triggerHotkey.DisplayName})";
            }

            if (_isMultiSelectActive && ActiveFavouritesCount > 1)
            {
                return $"Start All ({ActiveFavouritesCount})";
            }

            return _activeMode == AppWorkMode.MacroRecorder
                ? $"Play ({PresetTriggerHotkeyDisplay})"
                : $"Start ({PresetTriggerHotkeyDisplay})";
        }
    }

    public string FooterHintText =>
        $"Default Start/Stop: {_triggerHotkey.DisplayName}  •  Emergency Stop: {_emergencyStopHotkey.DisplayName}";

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

            if (_runningFavourites.Count > 1)
            {
                return $"{_runningFavourites.Count} active presets";
            }

            if (_macroPlayback.IsPlaying)
            {
                return _playbackTotalIterations.HasValue
                    ? $"Pass {_playbackIteration}/{_playbackTotalIterations}"
                    : $"Pass {_playbackIteration}";
            }

            return _activeMode switch
            {
                AppWorkMode.MouseClicker => _selectedMouseClickType == MouseClickType.Hold
                    ? (_mouseSpamEngine.IsRunning ? "Holding button" : "Hold mode")
                    : $"{_mouseClickCount:N0} clicks",
                AppWorkMode.MacroRecorder when _selectedMacro is not null => _selectedMacro.Summary,
                AppWorkMode.MacroRecorder => "0 macros selected",
                _ => _keyboardHoldMode
                    ? (_spamEngine.IsRunning ? "Holding key" : "Hold mode")
                    : $"{_pressCount:N0} presses"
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

            TriggerHotkey = settings.TriggerHotkey ?? KeyBindingFactory.DefaultTriggerHotkey;
            EmergencyStopHotkey = settings.EmergencyStopHotkey ?? KeyBindingFactory.DefaultEmergencyStopHotkey;
            _recordToggleHotkeyExplicitlyCleared = settings.RecordToggleHotkeyExplicitlyCleared;
            _recordPauseHotkeyExplicitlyCleared = settings.RecordPauseHotkeyExplicitlyCleared;
            RecordToggleHotkey = settings.RecordToggleHotkey;
            RecordPauseHotkey = settings.RecordPauseHotkey;
            SoundOnToggle = settings.SoundOnToggle;
            MinimizeToTray = settings.MinimizeToTray;

            _customThemes.Clear();
            if (settings.CustomThemes is not null)
            {
                _customThemes.AddRange(settings.CustomThemes.Select(t => t.Clone()));
            }
            RebuildAvailableThemes(settings.ActiveThemeId);
            _themeService.ApplyThemeToApplication(_themeService.ResolveTheme(_activeThemeId, _customThemes));

            _generalConfig = settings.ExtractGeneralConfiguration();
            _profileManager.LoadFromSettings(settings);

            // Always start in General section on startup.
            _activeSection = AppSection.General;
            HydrateUiFromConfig(_generalConfig);

            OnPropertyChanged(nameof(IsGeneralSection));
            OnPropertyChanged(nameof(IsFocusedAppsSection));
            OnPropertyChanged(nameof(IsProfileWorkspaceVisible));
            NotifyFavouritesProperties();
            NotifyMacroCollectionProperties();
            NotifyStatusProperties();
        }
        finally
        {
            _isHydrating = false;
        }
    }

    private void HydrateUiFromConfig(PresetConfiguration config)
    {
        var sanitized = SettingsStoreService.SanitizePresetConfiguration(config, KeyBindingFactory.DefaultTargetKey);

        TargetKey = sanitized.Keyboard.TargetKey ?? KeyBindingFactory.DefaultTargetKey;
        MinutesText = sanitized.Keyboard.Minutes.ToString();
        SecondsText = sanitized.Keyboard.Seconds.ToString();
        MillisecondsText = sanitized.Keyboard.Milliseconds.ToString();
        RandomOffsetEnabled = sanitized.Keyboard.RandomOffsetEnabled;
        RandomOffsetMsText = sanitized.Keyboard.RandomOffsetMs.ToString();
        KeyboardHoldMode = sanitized.Keyboard.HoldKey;

        SelectedMouseButtonOption = MouseButtonLabels.All.FirstOrDefault(o => o.Button == sanitized.Mouse.MouseButton)
            ?? MouseButtonLabels.All[0];
        SelectedMouseClickType = sanitized.Mouse.MouseClickType;
        MouseMinutesText = sanitized.Mouse.Minutes.ToString();
        MouseSecondsText = sanitized.Mouse.Seconds.ToString();
        MouseMillisecondsText = sanitized.Mouse.Milliseconds.ToString();
        MouseRandomOffsetEnabled = sanitized.Mouse.RandomOffsetEnabled;
        MouseRandomOffsetMsText = sanitized.Mouse.RandomOffsetMs.ToString();
        MouseUseFixedPosition = sanitized.Mouse.UseFixedPosition;
        MouseFixedXText = sanitized.Mouse.FixedX.ToString();
        MouseFixedYText = sanitized.Mouse.FixedY.ToString();

        _savedTargetWindowProcessName = sanitized.Focus.TargetWindowProcessName;
        OnlyWhenWindowFocused = sanitized.Focus.OnlyWhenWindowFocused;
        ApplyMatchedWindow(_savedTargetWindowProcessName);

        Favourites.Clear();
        foreach (var item in sanitized.Favourites)
        {
            Favourites.Add(item);
        }

        SavedMacros.Clear();
        foreach (var macro in sanitized.Macro.Macros)
        {
            SavedMacros.Add(macro);
        }

        SelectedPlaybackMode = sanitized.Macro.LastMacroPlaybackMode;
        MacroRepeatCountText = Math.Max(1, sanitized.Macro.LastMacroRepeatCount).ToString();
        MacroPlaybackSpeed = sanitized.Macro.LastMacroPlaybackSpeed;
        RecordMouseInMacros = sanitized.Macro.RecordMouseInMacros;
        ReplayMouseAtRecordedPosition = sanitized.Macro.ReplayMouseAtRecordedPosition;
        MouseRecordMode = sanitized.Macro.MouseRecordMode;
        MacroCoordinateMode = sanitized.Macro.MacroCoordinateMode;
        RecordingCountdownEnabled = sanitized.Macro.RecordingCountdownEnabled;

        SelectedMacro = !string.IsNullOrWhiteSpace(sanitized.Macro.LastSelectedMacroId)
            ? SavedMacros.FirstOrDefault(m => m.Id == sanitized.Macro.LastSelectedMacroId) ?? SavedMacros.FirstOrDefault()
            : SavedMacros.FirstOrDefault();

        // Ensure every saved macro appears in the unified right-hand Favourites list.
        foreach (var macro in SavedMacros)
        {
            if (Favourites.All(f => f.Kind != FavouriteKind.Macro || f.MacroId != macro.Id))
            {
                Favourites.Insert(0, FavouritePresetHelper.CreateMacroFavourite(
                    macro.Name,
                    macro,
                    macro.DefaultPlaybackMode,
                    macro.DefaultRepeatCount));
            }
        }

        SelectedFavourite = null;
        if (SelectedMacro is not null)
        {
            var matchingFav = Favourites.FirstOrDefault(f => f.Kind == FavouriteKind.Macro && f.MacroId == SelectedMacro.Id);
            if (matchingFav is not null)
            {
                SelectedFavourite = matchingFav;
                SelectedPresetDetails = PresetDetailFormatter.BuildDetails(matchingFav, SelectedMacro, _replayMouseAtRecordedPosition);
            }
            else
            {
                SelectedPresetDetails = PresetDetailFormatter.BuildMacroDetails(
                    SelectedMacro.Name,
                    SelectedMacro,
                    _selectedPlaybackMode,
                    Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText)),
                    _replayMouseAtRecordedPosition);
            }
        }
        else
        {
            SelectedPresetDetails = null;
        }

        _draftEvents = null;
        PresetTriggerHotkey = SelectedFavourite?.CustomTriggerHotkey;
        RefreshAllFavouriteTriggerBadges();
        RefreshRunningFavouriteFlags();
        RefreshFilteredFavourites();
        SyncCustomHotkeysToHook();
        ValidationMessage = null;
        NotifyFavouritesProperties();
        NotifyMultiSelectProperties();
        NotifyMacroCollectionProperties();
        NotifyRecordingProperties();
        NotifyStatusProperties();
    }

    private PresetConfiguration CaptureCurrentUiToConfig() => new()
    {
        Keyboard = new KeyboardPresetConfig
        {
            TargetKey = _targetKey,
            Minutes = ParseNonNegativeInt(_minutesText),
            Seconds = ParseNonNegativeInt(_secondsText),
            Milliseconds = ParseNonNegativeInt(_millisecondsText),
            RandomOffsetEnabled = _randomOffsetEnabled,
            RandomOffsetMs = ParseNonNegativeInt(_randomOffsetMsText),
            HoldKey = _keyboardHoldMode
        },
        Mouse = new MousePresetConfig
        {
            MouseButton = _selectedMouseButtonOption.Button,
            MouseClickType = _selectedMouseClickType,
            Minutes = ParseNonNegativeInt(_mouseMinutesText),
            Seconds = ParseNonNegativeInt(_mouseSecondsText),
            Milliseconds = ParseNonNegativeInt(_mouseMillisecondsText),
            RandomOffsetEnabled = _mouseRandomOffsetEnabled,
            RandomOffsetMs = ParseNonNegativeInt(_mouseRandomOffsetMsText),
            UseFixedPosition = _mouseUseFixedPosition,
            FixedX = ParseSignedInt(_mouseFixedXText),
            FixedY = ParseSignedInt(_mouseFixedYText)
        },
        Macro = new MacroPresetConfig
        {
            Macros = SavedMacros.ToList(),
            LastSelectedMacroId = _selectedMacro?.Id,
            LastMacroPlaybackMode = _selectedPlaybackMode,
            LastMacroRepeatCount = Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText)),
            LastMacroPlaybackSpeed = _macroPlaybackSpeed,
            RecordMouseInMacros = _recordMouseInMacros,
            ReplayMouseAtRecordedPosition = _replayMouseAtRecordedPosition,
            MouseRecordMode = _mouseRecordMode,
            MacroCoordinateMode = _macroCoordinateMode,
            RecordingCountdownEnabled = _recordingCountdownEnabled
        },
        Favourites = Favourites.ToList(),
        Focus = new FocusPresetConfig
        {
            OnlyWhenWindowFocused = _onlyWhenWindowFocused,
            TargetWindowProcessName = _selectedWindow?.ProcessName ?? _savedTargetWindowProcessName
        }
    };

    private void FlushActiveConfigFromUi()
    {
        if (_isHydrating)
        {
            return;
        }

        var captured = CaptureCurrentUiToConfig();
        if (_activeSection == AppSection.General)
        {
            _generalConfig = captured;
        }
        else if (_activeProfile is not null)
        {
            _activeProfile.Configuration = captured;
            _activeProfile.UpdatedUtc = DateTime.UtcNow;
        }
    }

    private void SwitchSection(AppSection targetSection)
    {
        if (_activeSection == targetSection)
        {
            return;
        }

        StopAllActiveOperations();
        FlushActiveConfigFromUi();
        SaveSettingsNow();

        _isHydrating = true;
        try
        {
            ActiveSection = targetSection;

            if (targetSection == AppSection.General)
            {
                HydrateUiFromConfig(_generalConfig);
            }
            else
            {
                RefreshRunningApps();
                RefreshAvailableProfiles(autoSelectUnique: true);

                if (_activeProfile is not null)
                {
                    HydrateUiFromConfig(_activeProfile.Configuration);
                }
            }
        }
        finally
        {
            _isHydrating = false;
        }

        RefreshShareCodePreview();
        NotifyProfileContextProperties();
        NotifyStatusProperties();
    }

    private void OnForegroundAppChanged(DetectedAppInfo? app)
    {
        _dispatcher.BeginInvoke(() =>
        {
            if (!_disposed)
            {
                ApplyDetectedApp(app, allowAutoSelect: _activeSection == AppSection.FocusedApps && !IsRunning && !_macroRecorder.IsRecording);
            }
        });
    }

    private void RefreshDetectedAppAndWindows()
    {
        var current = _applicationDetection.RefreshNow();
        RefreshRunningApps();
        RefreshOpenWindows();
        ApplyDetectedApp(current, allowAutoSelect: _activeSection == AppSection.FocusedApps && !IsRunning && !_macroRecorder.IsRecording);
    }

    private void RefreshRunningApps()
    {
        var apps = _applicationDetection.GetRunningApplications();
        RunningApps.Clear();
        foreach (var app in apps)
        {
            RunningApps.Add(app);
        }
    }

    private void SelectRunningAppManually(DetectedAppInfo? app)
    {
        if (app is null)
        {
            return;
        }

        ApplyDetectedApp(app, allowAutoSelect: _activeSection == AppSection.FocusedApps && !IsRunning && !_macroRecorder.IsRecording);
    }

    private void ApplyDetectedApp(DetectedAppInfo? app, bool allowAutoSelect)
    {
        DetectedApp = app;

        if (app is null)
        {
            _detectedAppIconFileName = null;
            DetectedAppIcon = null;
        }
        else
        {
            _detectedAppIconFileName = _iconService.EnsureNativeAppIconCached(app.ExecutablePath, app.WindowHandle);

            var existingPlatform = FindExistingPlatform(app);
            if (existingPlatform is not null && !string.IsNullOrWhiteSpace(_detectedAppIconFileName))
            {
                existingPlatform.CachedIconFileName = _detectedAppIconFileName;
            }

            DetectedAppIcon = _iconService.LoadDisplayIcon(_detectedAppIconFileName, null, false);
        }

        RefreshAvailableProfiles(autoSelectUnique: allowAutoSelect);
    }

    private void RefreshAvailableProfiles(bool autoSelectUnique)
    {
        var match = _profileManager.ResolveMatchesForApp(_detectedApp);
        ProfileMatchBannerText = match.StatusMessage;

        var items = new List<ProfileDisplayItem>();
        if (_showAllProfiles || _detectedApp is null)
        {
            foreach (var profile in _profileManager.Profiles)
            {
                var assoc = match.MatchingAssociations.FirstOrDefault(a => a.ProfileId == profile.Id)
                            ?? _profileManager.Associations.FirstOrDefault(a => a.ProfileId == profile.Id);
                var platform = assoc is not null
                    ? _profileManager.Platforms.FirstOrDefault(p => p.Id == assoc.PlatformId)
                    : match.Platform;

                items.Add(BuildDisplayItem(profile, assoc, platform));
            }
        }
        else
        {
            foreach (var assoc in match.MatchingAssociations)
            {
                var profile = _profileManager.Profiles.FirstOrDefault(p => p.Id == assoc.ProfileId);
                if (profile is null) continue;

                var platform = _profileManager.Platforms.FirstOrDefault(p => p.Id == assoc.PlatformId) ?? match.Platform;
                items.Add(BuildDisplayItem(profile, assoc, platform));
            }

            // Include an active session-only profile even if not yet linked to this platform.
            if (_activeProfile is { IsSessionOnly: true } && items.All(i => i.Profile.Id != _activeProfile.Id))
            {
                items.Insert(0, BuildDisplayItem(_activeProfile, _activeAssociation, match.Platform));
            }
        }

        _isUpdatingProfileSelection = true;
        try
        {
            AvailableProfiles.Clear();
            foreach (var item in items)
            {
                AvailableProfiles.Add(item);
            }

            ProfileDisplayItem? nextSelection = null;

            if (autoSelectUnique && !string.IsNullOrWhiteSpace(match.RecommendedProfileId))
            {
                nextSelection = AvailableProfiles.FirstOrDefault(i => i.Profile.Id == match.RecommendedProfileId);
            }
            else if (autoSelectUnique &&
                     match.Status is ProfileMatchStatus.AmbiguousMultipleProfiles or ProfileMatchStatus.MultiGameRequiresSelection or ProfileMatchStatus.NoProfilesForApp &&
                     !_showAllProfiles)
            {
                // Ambiguous or multi-game platform: require explicit selection instead of loading a possibly wrong profile.
                nextSelection = null;
            }
            else if (_activeProfile is not null)
            {
                nextSelection = AvailableProfiles.FirstOrDefault(i => i.Profile.Id == _activeProfile.Id);
            }

            if (!ReferenceEquals(_selectedProfileItem, nextSelection))
            {
                SetField(ref _selectedProfileItem, nextSelection, nameof(SelectedProfileItem));
                if (_activeSection == AppSection.FocusedApps)
                {
                    ActivateProfileItem(nextSelection);
                }
                else
                {
                    _activeProfile = nextSelection?.Profile;
                    _activeAssociation = nextSelection?.Association;
                    RefreshShareCodePreview();
                    NotifyProfileContextProperties();
                }
            }
            else if (_activeSection == AppSection.FocusedApps && _activeProfile is not null)
            {
                RefreshShareCodePreview();
                NotifyProfileContextProperties();
            }
        }
        finally
        {
            _isUpdatingProfileSelection = false;
        }
    }

    private ProfileDisplayItem BuildDisplayItem(
        GameProfile profile,
        ProfilePlatformAssociation? assoc,
        PlatformDefinition? platform)
    {
        var linkedCount = _profileManager.GetLinkedPlatformCount(profile.Id);
        var platformIcon = platform?.CachedIconFileName ?? _detectedAppIconFileName;
        var useOverlay = assoc?.UsePlatformOverlay ?? false;
        var compositeIcon = _iconService.LoadDisplayIcon(profile.Icon.CachedIconFileName, platformIcon, useOverlay);

        var keyLabel = profile.Configuration.Keyboard.TargetKey?.DisplayName ?? "?";
        var ms = IntervalCalculator.CalculateEffectiveIntervalMs(
            profile.Configuration.Keyboard.Minutes,
            profile.Configuration.Keyboard.Seconds,
            profile.Configuration.Keyboard.Milliseconds);
        var keyModeText = profile.Configuration.Keyboard.HoldKey ? "Hold" : $"{ms} ms";

        return new ProfileDisplayItem
        {
            Profile = profile,
            Association = assoc,
            Platform = platform,
            DisplayName = profile.Name,
            Subtitle = $"Key {keyLabel} ({keyModeText}) • {profile.Configuration.Macro.Macros.Count} macros • {profile.Configuration.Favourites.Count} favs",
            PlatformBadge = platform?.DisplayName ?? "Portable",
            TitleRuleSummary = !string.IsNullOrWhiteSpace(assoc?.WindowTitleContains)
                ? $"Title: \"{assoc.WindowTitleContains}\""
                : string.Empty,
            IsSessionOnly = profile.IsSessionOnly,
            LinkedPlatformCount = linkedCount,
            CompositeIcon = compositeIcon
        };
    }

    private void ActivateProfileItem(ProfileDisplayItem? item)
    {
        if (IsRunning || _macroRecorder.IsRecording)
        {
            StopAllActiveOperations();
        }

        if (_activeSection == AppSection.FocusedApps)
        {
            FlushActiveConfigFromUi();
        }

        _activeProfile = item?.Profile;
        _activeAssociation = item?.Association;

        if (_activeAssociation is not null)
        {
            _activeAssociation.LastUsedUtc = DateTime.UtcNow;
        }

        if (_activeSection == AppSection.FocusedApps && _activeProfile is not null)
        {
            _isHydrating = true;
            try
            {
                HydrateUiFromConfig(_activeProfile.Configuration);
            }
            finally
            {
                _isHydrating = false;
            }
        }

        RefreshShareCodePreview();
        NotifyProfileContextProperties();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    public int GeneralFavouritesCount => _activeSection == AppSection.General
        ? Favourites.Count
        : _generalConfig.Favourites.Count;

    public bool HasGeneralFavourites => GeneralFavouritesCount > 0;

    public bool CanImportFromGeneralIntoEmptyState =>
        IsFocusedAppsSection && HasSelectedProfile && HasGeneralFavourites;

    public IReadOnlyList<FavouriteItem> GetGeneralFavouritesSnapshot()
    {
        if (_activeSection == AppSection.General)
        {
            FlushActiveConfigFromUi();
        }

        var globalTrigger = _triggerHotkey.DisplayName;
        var results = new List<FavouriteItem>(_generalConfig.Favourites.Count);
        foreach (var fav in _generalConfig.Favourites)
        {
            var cloned = PresetConfiguration.CloneFavourite(fav, regenerateIds: false);
            cloned.RefreshTriggerDisplay(globalTrigger);
            results.Add(cloned);
        }

        return results;
    }

    public int TransferPresetsFromGeneral(IReadOnlyCollection<string> favouriteIds, bool moveFromGeneral)
    {
        if (_activeSection != AppSection.FocusedApps || _activeProfile is null || favouriteIds is null || favouriteIds.Count == 0)
        {
            return 0;
        }

        FlushActiveConfigFromUi();

        var idSet = favouriteIds.ToHashSet(StringComparer.Ordinal);
        var toTransfer = _generalConfig.Favourites
            .Where(f => idSet.Contains(f.Id))
            .ToList();

        if (toTransfer.Count == 0)
        {
            return 0;
        }

        var macroIdMap = new Dictionary<string, string>(StringComparer.Ordinal);
        var globalTrigger = _triggerHotkey.DisplayName;

        foreach (var fav in toTransfer)
        {
            if (fav.Kind == FavouriteKind.Macro &&
                !string.IsNullOrWhiteSpace(fav.MacroId) &&
                !macroIdMap.ContainsKey(fav.MacroId))
            {
                var sourceMacro = _generalConfig.Macro.Macros.FirstOrDefault(m => m.Id == fav.MacroId);
                if (sourceMacro is not null)
                {
                    var newMacroId = Guid.NewGuid().ToString("N");
                    macroIdMap[sourceMacro.Id] = newMacroId;
                    SavedMacros.Add(MacroPresetConfig.CloneMacro(sourceMacro, macroIdMap));
                }
            }

            var clonedFav = PresetConfiguration.CloneFavourite(fav, regenerateIds: true, macroIdMap);
            clonedFav.RefreshTriggerDisplay(globalTrigger);
            Favourites.Add(clonedFav);
        }

        if (moveFromGeneral)
        {
            _generalConfig.Favourites.RemoveAll(f => idSet.Contains(f.Id));
            var stillReferencedMacroIds = _generalConfig.Favourites
                .Where(f => f.Kind == FavouriteKind.Macro && !string.IsNullOrWhiteSpace(f.MacroId))
                .Select(f => f.MacroId!)
                .ToHashSet(StringComparer.Ordinal);

            _generalConfig.Macro.Macros.RemoveAll(m =>
                macroIdMap.ContainsKey(m.Id) && !stillReferencedMacroIds.Contains(m.Id));

            if (!string.IsNullOrWhiteSpace(_generalConfig.Macro.LastSelectedMacroId) &&
                _generalConfig.Macro.Macros.All(m => m.Id != _generalConfig.Macro.LastSelectedMacroId))
            {
                _generalConfig.Macro.LastSelectedMacroId = _generalConfig.Macro.Macros.FirstOrDefault()?.Id;
            }
        }

        RefreshFilteredFavourites();
        NotifyFavouritesProperties();
        NotifyMacroCollectionProperties();
        SyncCustomHotkeysToHook();
        FlushActiveConfigFromUi();
        RefreshAvailableProfiles(autoSelectUnique: false);
        RefreshShareCodePreview();
        SaveSettingsNow();
        return toTransfer.Count;
    }

    public void CompleteCreateProfile(
        string name,
        ProfileIconInfo icon,
        string? windowTitleContains,
        bool usePlatformOverlay,
        string? notes,
        bool copyFromGeneral = false)
    {
        var platform = _detectedApp is not null
            ? _profileManager.GetOrRegisterPlatform(_detectedApp, _detectedAppIconFileName)
            : null;

        PresetConfiguration initialConfig;
        if (copyFromGeneral)
        {
            if (_activeSection == AppSection.General)
            {
                FlushActiveConfigFromUi();
            }

            initialConfig = _generalConfig.Clone(regenerateIds: true);
            initialConfig.Focus.TargetWindowProcessName = null;
        }
        else
        {
            initialConfig = PresetConfiguration.CreateDefault();
        }

        var created = _profileManager.CreateProfile(
            name,
            platform,
            icon,
            windowTitleContains,
            usePlatformOverlay,
            initialConfig,
            isSessionOnly: false,
            notes: notes);

        SwitchToProfileAfterMutation(created.Id);
    }

    public void CompleteEditActiveProfile(
        string newName,
        ProfileIconInfo newIcon,
        string? windowTitleContains,
        bool usePlatformOverlay,
        string? notes)
    {
        if (_activeProfile is null)
        {
            return;
        }

        FlushActiveConfigFromUi();
        _profileManager.UpdateProfileMetadata(_activeProfile.Id, newName, newIcon, notes);

        if (_activeAssociation is not null)
        {
            _profileManager.UpdateAssociation(_activeAssociation.Id, windowTitleContains, usePlatformOverlay);
        }
        else if (_detectedApp is not null)
        {
            var platform = _profileManager.GetOrRegisterPlatform(_detectedApp, _detectedAppIconFileName);
            _profileManager.LinkProfileToPlatform(_activeProfile.Id, platform, windowTitleContains, usePlatformOverlay);
        }

        SwitchToProfileAfterMutation(_activeProfile.Id);
    }

    public void CompleteLinkExistingProfile(
        GameProfile existingProfile,
        string? windowTitleContains,
        bool usePlatformOverlay)
    {
        ArgumentNullException.ThrowIfNull(existingProfile);

        if (_detectedApp is null)
        {
            return;
        }

        var platform = _profileManager.GetOrRegisterPlatform(_detectedApp, _detectedAppIconFileName);
        _profileManager.LinkProfileToPlatform(existingProfile.Id, platform, windowTitleContains, usePlatformOverlay);

        SwitchToProfileAfterMutation(existingProfile.Id);
    }

    public void ApplyOnlineSuggestion(OnlinePresetSuggestion suggestion)
    {
        ArgumentNullException.ThrowIfNull(suggestion);
        if (!suggestion.HasApplicablePreset)
        {
            return;
        }

        StopAllActiveOperations();

        _isHydrating = true;
        try
        {
            if (suggestion.SuggestedKeyboard is not null)
            {
                var kb = suggestion.SuggestedKeyboard;
                if (kb.TargetKey is not null)
                {
                    var check = KeyConflictValidator.ValidateCandidate(
                        KeyAssignmentRole.TargetKey,
                        kb.TargetKey,
                        kb.TargetKey,
                        _triggerHotkey,
                        _emergencyStopHotkey);
                    if (check.IsValid)
                    {
                        TargetKey = kb.TargetKey;
                    }
                }

                MinutesText = Math.Max(0, kb.Minutes).ToString();
                SecondsText = Math.Max(0, kb.Seconds).ToString();
                MillisecondsText = Math.Max(IntervalCalculator.MinimumIntervalMs, kb.Milliseconds).ToString();
                RandomOffsetEnabled = kb.RandomOffsetEnabled;
                RandomOffsetMsText = Math.Max(0, kb.RandomOffsetMs).ToString();
                ActiveMode = AppWorkMode.Spammer;
            }

            if (suggestion.SuggestedMouse is not null)
            {
                var m = suggestion.SuggestedMouse;
                SelectedMouseButtonOption = MouseButtonLabels.All.FirstOrDefault(o => o.Button == m.MouseButton)
                    ?? MouseButtonLabels.All[0];
                SelectedMouseClickType = m.MouseClickType;
                MouseMinutesText = Math.Max(0, m.Minutes).ToString();
                MouseSecondsText = Math.Max(0, m.Seconds).ToString();
                MouseMillisecondsText = Math.Max(IntervalCalculator.MinimumIntervalMs, m.Milliseconds).ToString();
                MouseRandomOffsetEnabled = m.RandomOffsetEnabled;
                MouseRandomOffsetMsText = Math.Max(0, m.RandomOffsetMs).ToString();
                MouseUseFixedPosition = m.UseFixedPosition;
                MouseFixedXText = m.FixedX.ToString();
                MouseFixedYText = m.FixedY.ToString();
                if (suggestion.SuggestedKeyboard is null)
                {
                    ActiveMode = AppWorkMode.MouseClicker;
                }
            }
        }
        finally
        {
            _isHydrating = false;
        }

        FlushActiveConfigFromUi();
        RefreshAvailableProfiles(autoSelectUnique: false);
        RefreshShareCodePreview();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    public void ApplyImportedProfile(GameProfile importedProfile, bool linkToDetectedApp, string? titleRule)
    {
        ArgumentNullException.ThrowIfNull(importedProfile);

        PlatformDefinition? platform = null;
        if (linkToDetectedApp && _detectedApp is not null)
        {
            platform = _profileManager.GetOrRegisterPlatform(_detectedApp, _detectedAppIconFileName);
        }

        var useOverlay = platform?.IsMultiGamePlatform ?? false;
        var created = _profileManager.CreateProfile(
            importedProfile.Name,
            platform,
            importedProfile.Icon,
            titleRule,
            useOverlay,
            importedProfile.Configuration,
            isSessionOnly: importedProfile.IsSessionOnly,
            notes: importedProfile.Notes,
            sourceAttribution: importedProfile.SourceAttribution);

        if (_activeSection != AppSection.FocusedApps)
        {
            SwitchSection(AppSection.FocusedApps);
        }

        SwitchToProfileAfterMutation(created.Id);
    }

    private void ForkActiveProfile()
    {
        if (_activeProfile is null)
        {
            return;
        }

        var platform = _activeAssociation is not null
            ? _profileManager.Platforms.FirstOrDefault(p => p.Id == _activeAssociation.PlatformId)
            : (_detectedApp is not null ? _profileManager.GetOrRegisterPlatform(_detectedApp, _detectedAppIconFileName) : null);

        if (platform is null)
        {
            return;
        }

        FlushActiveConfigFromUi();
        var forked = _profileManager.ForkProfileForPlatform(_activeProfile.Id, platform);
        SwitchToProfileAfterMutation(forked.Id);
    }

    private void SaveActiveSessionProfilePermanently()
    {
        if (_activeProfile is null || !_activeProfile.IsSessionOnly)
        {
            return;
        }

        FlushActiveConfigFromUi();
        _profileManager.SaveSessionProfilePermanently(_activeProfile.Id);
        SwitchToProfileAfterMutation(_activeProfile.Id);
    }

    public int SavedFocusedProfilesCount => _profileManager.Profiles.Count;

    public string SavedFocusedProfilesSummary => SavedFocusedProfilesCount switch
    {
        0 => "No saved focused app profiles yet",
        1 => "1 saved focused app profile",
        var count => $"{count} saved focused app profiles"
    };

    public IReadOnlyList<SavedProfileOverviewItem> GetAllSavedProfilesOverview()
    {
        var results = new List<SavedProfileOverviewItem>();
        foreach (var profile in _profileManager.Profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
        {
            var assocs = _profileManager.Associations
                .Where(a => a.ProfileId == profile.Id)
                .ToList();

            var platformLabels = new List<string>();
            var firstPlatformIcon = (string?)null;
            foreach (var assoc in assocs)
            {
                var platform = _profileManager.Platforms.FirstOrDefault(p => p.Id == assoc.PlatformId);
                if (platform is null)
                {
                    continue;
                }

                firstPlatformIcon ??= platform.CachedIconFileName;
                var label = string.IsNullOrWhiteSpace(assoc.WindowTitleContains)
                    ? platform.DisplayName
                    : $"{platform.DisplayName} (\"{assoc.WindowTitleContains}\")";
                platformLabels.Add(label);
            }

            var linkedCount = _profileManager.GetLinkedPlatformCount(profile.Id);
            var keyName = profile.Configuration.Keyboard.TargetKey?.DisplayName ?? "?";
            var favCount = profile.Configuration.Favourites.Count;
            var macroCount = profile.Configuration.Macro.Macros.Count;

            results.Add(new SavedProfileOverviewItem
            {
                ProfileId = profile.Id,
                Name = profile.Name,
                Icon = _iconService.LoadDisplayIcon(profile.Icon.CachedIconFileName, firstPlatformIcon, usePlatformOverlay: false),
                LinkedPlatformsSummary = platformLabels.Count > 0
                    ? $"Linked to: {string.Join(", ", platformLabels)}"
                    : "Not linked to any app/platform yet",
                ConfigSummary = $"Key {keyName} • {favCount} favourite{(favCount == 1 ? string.Empty : "s")} • {macroCount} macro{(macroCount == 1 ? string.Empty : "s")}",
                IsSessionOnly = profile.IsSessionOnly,
                IsSharedAcrossPlatforms = linkedCount > 1,
                IsActive = _activeProfile?.Id == profile.Id
            });
        }

        return results;
    }

    public bool DeleteProfileById(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return false;
        }

        var exists = _profileManager.Profiles.Any(p => string.Equals(p.Id, profileId, StringComparison.Ordinal));
        if (!exists)
        {
            return false;
        }

        var wasActive = _activeProfile is not null &&
                        string.Equals(_activeProfile.Id, profileId, StringComparison.Ordinal);

        if (wasActive)
        {
            StopAllActiveOperations();
        }

        _profileManager.DeleteProfile(profileId);

        if (wasActive)
        {
            _activeProfile = null;
            _activeAssociation = null;
        }

        RefreshAvailableProfiles(autoSelectUnique: false);
        RefreshShareCodePreview();
        NotifyProfileContextProperties();
        SaveSettingsNow();
        return true;
    }

    public void SelectProfileById(string profileId)
    {
        if (string.IsNullOrWhiteSpace(profileId))
        {
            return;
        }

        if (_profileManager.Profiles.All(p => !string.Equals(p.Id, profileId, StringComparison.Ordinal)))
        {
            return;
        }

        SwitchSection(AppSection.FocusedApps);
        SwitchToProfileAfterMutation(profileId);
    }

    private void DeleteActiveProfile()
    {
        if (_activeProfile is null)
        {
            return;
        }

        StopAllActiveOperations();
        var targetId = _activeProfile.Id;
        var linkedCount = _profileManager.GetLinkedPlatformCount(targetId);

        if (linkedCount > 1 && _activeAssociation is not null && !_showAllProfiles)
        {
            _profileManager.UnlinkAssociation(_activeAssociation.Id);
        }
        else
        {
            _profileManager.DeleteProfile(targetId);
        }

        _activeProfile = null;
        _activeAssociation = null;
        RefreshAvailableProfiles(autoSelectUnique: false);
        RefreshShareCodePreview();
        NotifyProfileContextProperties();
        SaveSettingsNow();
    }

    private void SwitchToProfileAfterMutation(string profileId)
    {
        RefreshAvailableProfiles(autoSelectUnique: false);
        var match = AvailableProfiles.FirstOrDefault(i => i.Profile.Id == profileId);
        if (match is null && !_showAllProfiles)
        {
            _showAllProfiles = true;
            OnPropertyChanged(nameof(ShowAllProfiles));
            RefreshAvailableProfiles(autoSelectUnique: false);
            match = AvailableProfiles.FirstOrDefault(i => i.Profile.Id == profileId);
        }

        SelectedProfileItem = match;
        RefreshShareCodePreview();
        NotifyProfileContextProperties();
        SaveSettingsNow();
    }

    private void RefreshShareCodePreview()
    {
        if (_activeProfile is null)
        {
            _activeShareCodeFull = string.Empty;
            ActiveShareCodePreview = string.Empty;
            ActiveShareCodeStatus = "Select a profile to generate an offline share code.";
            OnPropertyChanged(nameof(CanShareActiveProfile));
            return;
        }

        FlushActiveConfigFromUi();
        var platformName = _selectedProfileItem?.Platform?.DisplayName ?? _detectedApp?.DisplayName;
        var titleRule = _activeAssociation?.WindowTitleContains;
        var shareIconBytes = _iconService.CreateShareIconPngBytes(_activeProfile.Icon.CachedIconFileName);

        var encoded = _presetShareService.ExportProfile(_activeProfile, platformName, titleRule, shareIconBytes);
        if (!encoded.Succeeded)
        {
            _activeShareCodeFull = string.Empty;
            ActiveShareCodePreview = string.Empty;
            ActiveShareCodeStatus = encoded.ErrorMessage ?? "Could not generate share code.";
        }
        else
        {
            _activeShareCodeFull = encoded.FullCode;
            ActiveShareCodePreview = encoded.ShortPreview;
            ActiveShareCodeStatus = encoded.IconOmittedDueToSize
                ? "Offline code ready (icon omitted to stay compact)"
                : "Offline code ready to share";
        }

        OnPropertyChanged(nameof(CanShareActiveProfile));
    }

    private void CopyActiveShareCode()
    {
        if (_activeProfile is null)
        {
            return;
        }

        FlushActiveConfigFromUi();
        var platformName = _selectedProfileItem?.Platform?.DisplayName ?? _detectedApp?.DisplayName;
        var titleRule = _activeAssociation?.WindowTitleContains;
        var shareIconBytes = _iconService.CreateShareIconPngBytes(_activeProfile.Icon.CachedIconFileName);

        var encoded = _presetShareService.ExportProfile(_activeProfile, platformName, titleRule, shareIconBytes);
        if (!encoded.Succeeded || string.IsNullOrWhiteSpace(encoded.FullCode))
        {
            ValidationMessage = encoded.ErrorMessage ?? "Could not export preset code.";
            return;
        }

        _activeShareCodeFull = encoded.FullCode;
        ActiveShareCodePreview = encoded.ShortPreview;
        ActiveShareCodeStatus = "Complete code copied to clipboard!";

        try
        {
            System.Windows.Clipboard.SetText(encoded.FullCode);
            ShareCodeCopied?.Invoke(_activeProfile.Name, encoded);
        }
        catch
        {
            ValidationMessage = "Unable to access Windows clipboard. Please try clicking Copy again.";
        }
    }

    private PlatformDefinition? FindExistingPlatform(DetectedAppInfo app)
        => _profileManager.Platforms.FirstOrDefault(p =>
               !string.IsNullOrWhiteSpace(app.ExecutableName) &&
               string.Equals(p.ExecutableName, app.ExecutableName, StringComparison.OrdinalIgnoreCase))
           ?? _profileManager.Platforms.FirstOrDefault(p =>
               string.Equals(p.ProcessName, app.ProcessName, StringComparison.OrdinalIgnoreCase))
           ?? _profileManager.Platforms.FirstOrDefault(p =>
               ApplicationMetadataResolver.AreSamePlatformFamily(p.ProcessName, app.ProcessName));

    private void NotifyProfileContextProperties()
    {
        OnPropertyChanged(nameof(HasSelectedProfile));
        OnPropertyChanged(nameof(IsProfileWorkspaceVisible));
        OnPropertyChanged(nameof(ActiveProfileContextText));
        OnPropertyChanged(nameof(HasActiveProfileContext));
        OnPropertyChanged(nameof(IsSelectedProfileSessionOnly));
        OnPropertyChanged(nameof(IsSelectedProfileShared));
        OnPropertyChanged(nameof(CanShareActiveProfile));
        OnPropertyChanged(nameof(ActiveProfileNotes));
        OnPropertyChanged(nameof(HasActiveProfileNotes));
        OnPropertyChanged(nameof(SavedFocusedProfilesCount));
        OnPropertyChanged(nameof(SavedFocusedProfilesSummary));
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
        var item = FavouritePresetHelper.CreateKeyFavourite(_newFavouriteName, _targetKey, _presetTriggerHotkey);
        item.RefreshTriggerDisplay(_triggerHotkey.DisplayName);
        Favourites.Insert(0, item);
        NewFavouriteName = string.Empty;
        ValidationMessage = null;
        RefreshFilteredFavourites();
        SyncCustomHotkeysToHook();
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
            processName,
            _keyboardHoldMode,
            _presetTriggerHotkey);

        item.RefreshTriggerDisplay(_triggerHotkey.DisplayName);
        Favourites.Insert(0, item);
        NewFavouriteName = string.Empty;
        ValidationMessage = null;
        RefreshFilteredFavourites();
        SyncCustomHotkeysToHook();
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
            processName,
            _presetTriggerHotkey);

        item.RefreshTriggerDisplay(_triggerHotkey.DisplayName);
        Favourites.Insert(0, item);
        NewFavouriteName = string.Empty;
        ValidationMessage = null;
        RefreshFilteredFavourites();
        SyncCustomHotkeysToHook();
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
            repeatCount,
            _presetTriggerHotkey,
            _macroPlaybackSpeed);

        item.RefreshTriggerDisplay(_triggerHotkey.DisplayName);
        Favourites.Insert(0, item);
        NewFavouriteName = string.Empty;
        ValidationMessage = null;
        RefreshFilteredFavourites();
        SyncCustomHotkeysToHook();
        NotifyFavouritesProperties();
        SaveSettingsNow();
    }

    private void LoadFavourite(FavouriteItem? item)
    {
        if (item is null)
        {
            return;
        }

        if (_isMultiSelectActive)
        {
            ToggleMultiActiveFavourite(item);
            return;
        }

        StopAllActiveOperations();

        if (!TryHydrateEditorFromFavourite(item, out var linkedMacro))
        {
            return;
        }

        SelectedFavourite = item;
        PresetTriggerHotkey = item.CustomTriggerHotkey;
        SelectedPresetDetails = PresetDetailFormatter.BuildDetails(item, linkedMacro, _replayMouseAtRecordedPosition);
        ValidateFocusSelection();
        SyncCustomHotkeysToHook();
        NotifyMultiSelectProperties();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void ToggleMultiActiveFavourite(FavouriteItem item)
    {
        if (item.IsSelected)
        {
            item.IsSelected = false;
            StopEngineForFavourite(item.Id);

            if (ReferenceEquals(_selectedFavourite, item))
            {
                RecomputeSelectedFavouriteAfterDeselect();
            }

            RefreshRunningFavouriteFlags();
            SyncCustomHotkeysToHook();
            NotifyMultiSelectProperties();
            NotifyStatusProperties();
            SaveSettingsNow();
            return;
        }

        if (item.Kind == FavouriteKind.Macro && SavedMacros.All(m => m.Id != item.MacroId))
        {
            ValidationMessage = $"Macro for favourite '{item.Name}' no longer exists.";
            return;
        }

        var existingActive = GetCurrentlySelectedOrRunningFavourites(excludeId: item.Id);
        var conflict = PresetOverlapDetector.FindConflict(
            existingActive,
            item,
            SavedMacros,
            "Cannot select overlapping presets together in Multi-Active mode.");

        if (conflict is not null)
        {
            var choice = PromptOverlapResolution(conflict);
            switch (choice)
            {
                case PresetOverlapChoice.KeepExisting:
                    ValidationMessage = null;
                    return;

                case PresetOverlapChoice.KeepIncoming:
                    foreach (var ex in conflict.ExistingPresets)
                    {
                        ex.IsSelected = false;
                        StopEngineForFavourite(ex.Id);
                    }
                    ValidationMessage = null;
                    break;

                case PresetOverlapChoice.KeepNone:
                    foreach (var ex in conflict.ExistingPresets)
                    {
                        ex.IsSelected = false;
                        StopEngineForFavourite(ex.Id);
                    }
                    item.IsSelected = false;
                    RecomputeSelectedFavouriteAfterDeselect();
                    ValidationMessage = null;
                    RefreshRunningFavouriteFlags();
                    SyncCustomHotkeysToHook();
                    NotifyMultiSelectProperties();
                    NotifyStatusProperties();
                    SaveSettingsNow();
                    return;

                default:
                    ValidationMessage = FormatOverlapBlockedMessage(conflict);
                    return;
            }
        }

        if (!TryHydrateEditorFromFavourite(item, out var linkedMacro))
        {
            return;
        }

        item.IsSelected = true;
        _selectedFavourite = item;
        OnPropertyChanged(nameof(SelectedFavourite));
        PresetTriggerHotkey = item.CustomTriggerHotkey;
        SelectedPresetDetails = PresetDetailFormatter.BuildDetails(item, linkedMacro, _replayMouseAtRecordedPosition);
        ValidateFocusSelection();
        RefreshRunningFavouriteFlags();
        SyncCustomHotkeysToHook();
        NotifyMultiSelectProperties();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void RecomputeSelectedFavouriteAfterDeselect()
    {
        var nextActive = Favourites.FirstOrDefault(f => f.IsSelected);
        _selectedFavourite = nextActive;
        OnPropertyChanged(nameof(SelectedFavourite));

        if (nextActive is not null && TryHydrateEditorFromFavourite(nextActive, out var nextMacro))
        {
            PresetTriggerHotkey = nextActive.CustomTriggerHotkey;
            SelectedPresetDetails = PresetDetailFormatter.BuildDetails(nextActive, nextMacro, _replayMouseAtRecordedPosition);
        }
        else
        {
            PresetTriggerHotkey = null;
            SelectedPresetDetails = null;
        }
    }

    private List<FavouriteItem> GetCurrentlySelectedOrRunningFavourites(string? excludeId = null)
    {
        var result = new List<FavouriteItem>();
        var seenIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var fav in Favourites)
        {
            if (fav.IsSelected && fav.Id != excludeId && seenIds.Add(fav.Id))
            {
                result.Add(fav);
            }
        }

        foreach (var slot in _runningFavourites.Values)
        {
            if (slot.Favourite.Id != excludeId && seenIds.Add(slot.Favourite.Id))
            {
                result.Add(slot.Favourite);
            }
        }

        return result;
    }

    private static string FormatOverlapBlockedMessage(PresetOverlapConflict conflict)
    {
        var existingNames = string.Join(", ", conflict.ExistingPresets.Select(p => $"'{p.Name}'"));
        var inputs = string.Join(", ", conflict.OverlappingInputLabels);
        return $"Blocked: '{conflict.IncomingPreset.Name}' overlaps with {existingNames} on {inputs}.";
    }

    private PresetOverlapChoice? PromptOverlapResolution(PresetOverlapConflict conflict)
    {
        _isResolvingOverlap = true;
        try
        {
            return ResolvePresetOverlapRequested?.Invoke(conflict);
        }
        finally
        {
            _isResolvingOverlap = false;
        }
    }

    private bool TryHydrateEditorFromFavourite(FavouriteItem item, out MacroDefinition? linkedMacro)
    {
        linkedMacro = null;

        if (item.Kind == FavouriteKind.Macro)
        {
            var targetMacro = SavedMacros.FirstOrDefault(m => m.Id == item.MacroId);
            if (targetMacro is null)
            {
                ValidationMessage = $"Macro for favourite '{item.Name}' no longer exists.";
                return false;
            }

            linkedMacro = targetMacro;
            _isHydrating = true;
            try
            {
                ValidationMessage = null;
                ActiveMode = AppWorkMode.MacroRecorder;
                SelectedMacro = targetMacro;
                SelectedPlaybackMode = item.MacroPlaybackMode ?? targetMacro.DefaultPlaybackMode;
                MacroRepeatCountText = Math.Max(1, item.MacroRepeatCount ?? targetMacro.DefaultRepeatCount).ToString();
                MacroPlaybackSpeed = item.MacroPlaybackSpeed ?? targetMacro.DefaultPlaybackSpeed;
            }
            finally
            {
                _isHydrating = false;
            }

            return true;
        }

        var (isValid, errorMessage) = FavouritePresetHelper.ValidateFavouriteLoad(
            item,
            _triggerHotkey,
            _emergencyStopHotkey);

        if (!isValid)
        {
            ValidationMessage = errorMessage;
            return false;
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
                    KeyboardHoldMode = item.HoldKey;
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

        return true;
    }

    private void CollapseMultiSelectionToSingle()
    {
        var keep = _selectedFavourite is { IsSelected: true }
            ? _selectedFavourite
            : Favourites.FirstOrDefault(f => f.IsSelected);

        foreach (var fav in Favourites)
        {
            var shouldKeep = ReferenceEquals(fav, keep);
            if (fav.IsSelected != shouldKeep)
            {
                fav.IsSelected = shouldKeep;
                if (!shouldKeep)
                {
                    StopEngineForFavourite(fav.Id);
                }
            }
        }

        _selectedFavourite = keep;
        OnPropertyChanged(nameof(SelectedFavourite));
        PresetTriggerHotkey = keep?.CustomTriggerHotkey;
        RefreshRunningFavouriteFlags();
    }

    private void StopEngineForFavourite(string favouriteId)
    {
        if (_runningFavourites.TryGetValue(favouriteId, out var slot))
        {
            StopAndCleanupSlot(slot, isEmergency: false);
        }
    }

    private void StopAndCleanupSlot(RunningFavouriteSlot slot, bool isEmergency = false)
    {
        _runningFavourites.Remove(slot.Favourite.Id);

        if (slot.SpamEngine is not null)
        {
            if (slot.SpamEngine.IsRunning || isEmergency)
            {
                slot.SpamEngine.Stop(isEmergency);
            }
        }
        else if (slot.MouseEngine is not null)
        {
            if (slot.MouseEngine.IsRunning || isEmergency)
            {
                slot.MouseEngine.Stop(isEmergency);
            }
        }
        else if (slot.MacroEngine is not null)
        {
            if (slot.MacroEngine.IsPlaying || isEmergency)
            {
                slot.MacroEngine.Stop(isEmergency);
            }
        }

        DetachAndDisposeIfOwned(slot);
    }

    private static void DetachAndDisposeIfOwned(RunningFavouriteSlot slot)
    {
        if (!slot.OwnsEngineInstance)
        {
            return;
        }

        if (slot.SpamEngine is not null)
        {
            if (slot.StateChangedHandler is not null) slot.SpamEngine.StateChanged -= slot.StateChangedHandler;
            if (slot.CountChangedHandler is not null) slot.SpamEngine.PressCountChanged -= slot.CountChangedHandler;
            slot.SpamEngine.Dispose();
        }
        else if (slot.MouseEngine is not null)
        {
            if (slot.StateChangedHandler is not null) slot.MouseEngine.StateChanged -= slot.StateChangedHandler;
            if (slot.CountChangedHandler is not null) slot.MouseEngine.ClickCountChanged -= slot.CountChangedHandler;
            slot.MouseEngine.Dispose();
        }
        else if (slot.MacroEngine is not null)
        {
            if (slot.StateChangedHandler is not null) slot.MacroEngine.StateChanged -= slot.StateChangedHandler;
            if (slot.IterationChangedHandler is not null) slot.MacroEngine.IterationChanged -= slot.IterationChangedHandler;
            slot.MacroEngine.Dispose();
        }
    }

    private ISpamEngineService? AcquireSpamEngine(out bool ownsInstance)
    {
        var primaryInUse = _spamEngine.IsRunning ||
            _runningFavourites.Values.Any(s => ReferenceEquals(s.SpamEngine, _spamEngine));
        if (!primaryInUse)
        {
            ownsInstance = false;
            return _spamEngine;
        }

        if (_spamEngineFactory is not null)
        {
            ownsInstance = true;
            return _spamEngineFactory();
        }

        if (_inputSender is not null)
        {
            ownsInstance = true;
            return new SpamEngineService(_inputSender, _windowFocusService);
        }

        ownsInstance = false;
        ValidationMessage = "Multiple simultaneous keyboard presets require an engine factory.";
        return null;
    }

    private IMouseSpamEngineService? AcquireMouseEngine(out bool ownsInstance)
    {
        var primaryInUse = _mouseSpamEngine.IsRunning ||
            _runningFavourites.Values.Any(s => ReferenceEquals(s.MouseEngine, _mouseSpamEngine));
        if (!primaryInUse)
        {
            ownsInstance = false;
            return _mouseSpamEngine;
        }

        if (_mouseSpamEngineFactory is not null)
        {
            ownsInstance = true;
            return _mouseSpamEngineFactory();
        }

        if (_inputSender is not null)
        {
            ownsInstance = true;
            return new MouseSpamEngineService(_inputSender, _windowFocusService);
        }

        ownsInstance = false;
        ValidationMessage = "Multiple simultaneous mouse presets require an engine factory.";
        return null;
    }

    private IMacroPlaybackService? AcquireMacroEngine(out bool ownsInstance)
    {
        var primaryInUse = _macroPlayback.IsPlaying ||
            _runningFavourites.Values.Any(s => ReferenceEquals(s.MacroEngine, _macroPlayback));
        if (!primaryInUse)
        {
            ownsInstance = false;
            return _macroPlayback;
        }

        if (_macroPlaybackFactory is not null)
        {
            ownsInstance = true;
            return _macroPlaybackFactory();
        }

        if (_inputSender is not null)
        {
            ownsInstance = true;
            return new MacroPlaybackService(_inputSender, _windowFocusService);
        }

        ownsInstance = false;
        ValidationMessage = "Multiple simultaneous macros require an engine factory.";
        return null;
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

    public void CompleteRenameFavourite(FavouriteItem item, string newName)
    {
        ArgumentNullException.ThrowIfNull(item);

        var trimmed = newName?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            ValidationMessage = "Preset name cannot be empty.";
            return;
        }

        ValidationMessage = null;
        item.Name = trimmed;

        if (item.Kind == FavouriteKind.Macro && !string.IsNullOrWhiteSpace(item.MacroId))
        {
            var macro = SavedMacros.FirstOrDefault(m => m.Id == item.MacroId);
            if (macro is not null)
            {
                macro.Name = trimmed;
                if (ReferenceEquals(_selectedMacro, macro))
                {
                    RenameMacroName = trimmed;
                }
            }

            foreach (var linkedFav in Favourites.Where(f => f.Kind == FavouriteKind.Macro && f.MacroId == item.MacroId))
            {
                linkedFav.Name = trimmed;
            }
        }

        if (ReferenceEquals(_selectedFavourite, item) && _selectedPresetDetails is not null)
        {
            SelectedPresetDetails = _selectedPresetDetails with { PresetName = trimmed };
        }

        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void DeleteFavourite(FavouriteItem? item)
    {
        if (item is null)
        {
            return;
        }

        if (Favourites.Remove(item))
        {
            StopEngineForFavourite(item.Id);

            if (item.Kind == FavouriteKind.Macro && !string.IsNullOrWhiteSpace(item.MacroId))
            {
                var stillReferenced = Favourites.Any(f => f.Kind == FavouriteKind.Macro && f.MacroId == item.MacroId);
                if (!stillReferenced)
                {
                    var macro = SavedMacros.FirstOrDefault(m => m.Id == item.MacroId);
                    if (macro is not null)
                    {
                        if (_macroPlayback.IsPlaying && ReferenceEquals(_selectedMacro, macro))
                        {
                            _macroPlayback.Stop();
                        }

                        SavedMacros.Remove(macro);
                        if (ReferenceEquals(_selectedMacro, macro))
                        {
                            SelectedMacro = SavedMacros.FirstOrDefault();
                        }

                        NotifyMacroCollectionProperties();
                    }
                }
            }

            if (ReferenceEquals(_selectedFavourite, item))
            {
                SelectedFavourite = _isMultiSelectActive ? Favourites.FirstOrDefault(f => f.IsSelected) : null;
                PresetTriggerHotkey = _selectedFavourite?.CustomTriggerHotkey;
                SelectedPresetDetails = null;
                RefreshSelectedMacroDetailsIfApplicable();
            }

            RefreshFilteredFavourites();
            RefreshRunningFavouriteFlags();
            SyncCustomHotkeysToHook();
            NotifyFavouritesProperties();
            NotifyMultiSelectProperties();
            NotifyStatusProperties();
            SaveSettingsNow();
        }
    }

    private void RefreshSelectedMacroDetailsIfApplicable()
    {
        if (_selectedFavourite is { Kind: FavouriteKind.Macro } fav && !string.IsNullOrWhiteSpace(fav.MacroId))
        {
            var macro = SavedMacros.FirstOrDefault(m => m.Id == fav.MacroId);
            if (macro is not null)
            {
                SelectedPresetDetails = PresetDetailFormatter.BuildMacroDetails(
                    fav.Name,
                    macro,
                    _selectedPlaybackMode,
                    Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText)),
                    _replayMouseAtRecordedPosition,
                    _macroPlaybackSpeed);
                return;
            }
        }

        if (IsMacroMode && _selectedMacro is not null)
        {
            SelectedPresetDetails = PresetDetailFormatter.BuildMacroDetails(
                _selectedMacro.Name,
                _selectedMacro,
                _selectedPlaybackMode,
                Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText)),
                _replayMouseAtRecordedPosition,
                _macroPlaybackSpeed);
        }
    }

    private void ApplyPlaybackSpeedPreset(string? speedText)
    {
        if (!string.IsNullOrWhiteSpace(speedText) &&
            double.TryParse(speedText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var parsed))
        {
            MacroPlaybackSpeed = parsed;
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

        if (_isRecordingCountdownActive)
        {
            CancelRecordingCountdown();
            if (_soundOnToggle)
            {
                _soundFeedback.PlayStopCue();
            }
            return;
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
        _recordingReferenceWindowProcessName = null;

        if (_recordingCountdownEnabled)
        {
            _isRecordingCountdownActive = true;
            _recordingCountdownSeconds = 3;
            RecordingStarted?.Invoke();
            NotifyRecordingProperties();
            NotifyStatusProperties();
            RecordingOverlayStateChanged?.Invoke();
            _recordingCountdownTimer.Start();
            return;
        }

        RecordingStarted?.Invoke();
        BeginActualRecording();
    }

    private void OnRecordingCountdownTick(object? sender, EventArgs e)
    {
        if (!_isRecordingCountdownActive)
        {
            _recordingCountdownTimer.Stop();
            return;
        }

        _recordingCountdownSeconds--;
        if (_recordingCountdownSeconds <= 0)
        {
            _recordingCountdownTimer.Stop();
            _isRecordingCountdownActive = false;
            BeginActualRecording();
            return;
        }

        NotifyRecordingProperties();
        NotifyStatusProperties();
        RecordingOverlayStateChanged?.Invoke();
    }

    private void CancelRecordingCountdown()
    {
        _recordingCountdownTimer.Stop();
        _isRecordingCountdownActive = false;
        _recordingCountdownSeconds = 0;
        NotifyRecordingProperties();
        NotifyStatusProperties();
        RecordingStopped?.Invoke();
    }

    private void BeginActualRecording()
    {
        WindowBounds? anchorBounds = null;
        if (_macroCoordinateMode == MacroCoordinateMode.WindowRelative)
        {
            var target = ResolveTargetWindowForExecution();
            if (target is not null)
            {
                anchorBounds = _windowFocusService.GetWindowBounds(target);
                _recordingReferenceWindowProcessName = target.ProcessName;
            }
            else
            {
                anchorBounds = _windowFocusService.GetForegroundWindowBounds(out var fgProcess);
                _recordingReferenceWindowProcessName = fgProcess;
            }
        }

        Func<(int X, int Y), (int X, int Y, bool IsRelative)>? transformer = null;
        if (_macroCoordinateMode == MacroCoordinateMode.WindowRelative && anchorBounds.HasValue)
        {
            var originLeft = anchorBounds.Value.Left;
            var originTop = anchorBounds.Value.Top;
            transformer = pt => (pt.X - originLeft, pt.Y - originTop, true);
        }

        var options = new MacroRecordingOptions(
            MouseRecordMode: _mouseRecordMode,
            CoordinateMode: _macroCoordinateMode,
            CoordinateTransformer: transformer);

        _macroRecorder.StartRecording(options);
        _keyboardHook.SetRecordingActive(true);
        _mouseHook.SetTrackMouseMove(_recordMouseInMacros && _mouseRecordMode == MouseRecordMode.ExactPath);
        _mouseHook.SetRecordingActive(_recordMouseInMacros);

        if (_soundOnToggle)
        {
            _soundFeedback.PlayStartCue();
        }

        NotifyRecordingProperties();
        NotifyStatusProperties();
        RecordingOverlayStateChanged?.Invoke();
    }

    private void TogglePauseRecording()
    {
        if (!_macroRecorder.IsRecording || _isRecordingCountdownActive)
        {
            return;
        }

        if (_macroRecorder.IsPaused)
        {
            _macroRecorder.ResumeRecording();
        }
        else
        {
            _macroRecorder.PauseRecording();
        }

        NotifyRecordingProperties();
        NotifyStatusProperties();
        RecordingOverlayStateChanged?.Invoke();
    }

    private void StopMacroRecording()
    {
        _recordingCountdownTimer.Stop();
        var wasCountdownOnly = _isRecordingCountdownActive && !_macroRecorder.IsRecording;
        _isRecordingCountdownActive = false;
        _recordingCountdownSeconds = 0;

        _keyboardHook.SetRecordingActive(false);
        _mouseHook.SetTrackMouseMove(false);
        _mouseHook.SetRecordingActive(false);

        if (wasCountdownOnly)
        {
            NotifyRecordingProperties();
            NotifyStatusProperties();
            RecordingStopped?.Invoke();
            return;
        }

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
        RecordingStopped?.Invoke();
    }

    public void CompleteEditSavedMacro(MacroDefinition macro, IReadOnlyList<MacroEvent> updatedEvents)
    {
        ArgumentNullException.ThrowIfNull(macro);
        ArgumentNullException.ThrowIfNull(updatedEvents);

        macro.Events = updatedEvents.ToList();
        var affectedFavs = Favourites.Where(f => f.Kind == FavouriteKind.Macro && f.MacroId == macro.Id).ToList();
        foreach (var fav in affectedFavs)
        {
            fav.MacroSummary = macro.Summary;
        }

        var activeAffected = affectedFavs.Where(f => f.IsSelected || _runningFavourites.ContainsKey(f.Id)).ToList();
        var selectionChanged = false;
        foreach (var editedFav in activeAffected)
        {
            if (!editedFav.IsSelected && !_runningFavourites.ContainsKey(editedFav.Id))
            {
                continue;
            }

            var others = GetCurrentlySelectedOrRunningFavourites(excludeId: editedFav.Id);
            var conflict = PresetOverlapDetector.FindConflict(
                others,
                editedFav,
                SavedMacros,
                $"Editing macro '{macro.Name}' introduced an overlapping input with another active/selected preset.");

            if (conflict is not null)
            {
                foreach (var ex in conflict.ExistingPresets)
                {
                    StopEngineForFavourite(ex.Id);
                }
                StopEngineForFavourite(editedFav.Id);

                var choice = PromptOverlapResolution(conflict);
                switch (choice)
                {
                    case PresetOverlapChoice.KeepExisting:
                        editedFav.IsSelected = false;
                        selectionChanged = true;
                        ValidationMessage = null;
                        break;

                    case PresetOverlapChoice.KeepIncoming:
                        foreach (var ex in conflict.ExistingPresets)
                        {
                            ex.IsSelected = false;
                        }
                        selectionChanged = true;
                        ValidationMessage = null;
                        break;

                    case PresetOverlapChoice.KeepNone:
                        foreach (var ex in conflict.ExistingPresets)
                        {
                            ex.IsSelected = false;
                        }
                        editedFav.IsSelected = false;
                        selectionChanged = true;
                        ValidationMessage = null;
                        break;

                    default:
                        editedFav.IsSelected = false;
                        selectionChanged = true;
                        ValidationMessage = FormatOverlapBlockedMessage(conflict);
                        break;
                }
            }
        }

        if (selectionChanged)
        {
            if (_selectedFavourite is not { IsSelected: true })
            {
                RecomputeSelectedFavouriteAfterDeselect();
            }

            RefreshRunningFavouriteFlags();
            SyncCustomHotkeysToHook();
            NotifyMultiSelectProperties();
        }

        RefreshSelectedMacroDetailsIfApplicable();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    public void CompleteEditDraftMacro(IReadOnlyList<MacroEvent> updatedEvents)
    {
        ArgumentNullException.ThrowIfNull(updatedEvents);

        _draftEvents = updatedEvents.ToList();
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
            DefaultPlaybackSpeed = _macroPlaybackSpeed,
            CoordinateMode = _draftEvents.Any(e => e.IsWindowRelative)
                ? MacroCoordinateMode.WindowRelative
                : MacroCoordinateMode.ScreenAbsolute,
            ReferenceWindowProcessName = _draftEvents.Any(e => e.IsWindowRelative)
                ? _recordingReferenceWindowProcessName
                : null,
            CreatedUtc = DateTime.UtcNow
        };

        SavedMacros.Insert(0, macro);
        SelectedMacro = macro;
        var macroFav = FavouritePresetHelper.CreateMacroFavourite(
            macro.Name,
            macro,
            _selectedPlaybackMode,
            Math.Max(1, ParseNonNegativeInt(_macroRepeatCountText)),
            _presetTriggerHotkey,
            _macroPlaybackSpeed);
        macroFav.RefreshTriggerDisplay(_triggerHotkey.DisplayName);
        Favourites.Insert(0, macroFav);

        var skipAutoSelectForOverlap = false;
        if (_isMultiSelectActive)
        {
            var existingActive = GetCurrentlySelectedOrRunningFavourites(excludeId: macroFav.Id);
            var overlap = PresetOverlapDetector.FindConflict(
                existingActive,
                macroFav,
                SavedMacros,
                "Recorded macro overlaps with an already selected preset.");
            if (overlap is not null)
            {
                skipAutoSelectForOverlap = true;
                macroFav.IsSelected = false;
                ValidationMessage = $"Saved '{macroFav.Name}', but left it unselected because it overlaps with {string.Join(", ", overlap.ExistingPresets.Select(p => $"'{p.Name}'"))} on {string.Join(", ", overlap.OverlappingInputLabels)}.";
            }
        }

        if (!skipAutoSelectForOverlap)
        {
            SelectedFavourite = macroFav;
            SelectedPresetDetails = PresetDetailFormatter.BuildDetails(macroFav, macro, _replayMouseAtRecordedPosition, _macroPlaybackSpeed);
            ValidationMessage = null;
        }

        _draftEvents = null;
        NewMacroName = string.Empty;

        RefreshFilteredFavourites();
        SyncCustomHotkeysToHook();
        NotifyRecordingProperties();
        NotifyMacroCollectionProperties();
        NotifyFavouritesProperties();
        NotifyMultiSelectProperties();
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

        foreach (var slot in _runningFavourites.Values.Where(s => s.Favourite.Kind == FavouriteKind.Macro && s.Favourite.MacroId == macro.Id).ToList())
        {
            StopAndCleanupSlot(slot);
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

        if (_macroRecorder.IsRecording || _isRecordingCountdownActive)
        {
            StopMacroRecording();
            if (_soundOnToggle)
            {
                _soundFeedback.PlayStopCue();
            }
            return;
        }

        if (IsRunning)
        {
            StopAllActiveOperations();
            if (_soundOnToggle)
            {
                _soundFeedback.PlayStopCue();
            }
            return;
        }

        if (_isMultiSelectActive)
        {
            var selected = Favourites.Where(f => f.IsSelected).ToList();
            if (selected.Count > 0)
            {
                StartFavouritesWithOverlapCheck(selected);
                return;
            }
        }

        var targetWindow = ResolveTargetWindowForExecution();
        if (_onlyWhenWindowFocused && targetWindow is null)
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
                targetWindow,
                _replayMouseAtRecordedPosition,
                _macroPlaybackSpeed);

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

        if (_macroRecorder.IsRecording || _isRecordingCountdownActive)
        {
            StopMacroRecording();
        }

        foreach (var slot in _runningFavourites.Values.ToList())
        {
            StopAndCleanupSlot(slot, isEmergency);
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

        _inputSender?.ReleaseAllHeldKeys();

        RefreshRunningFavouriteFlags();
        NotifyStatusProperties();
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

    private void ResetPresetTriggerHotkey()
    {
        ValidationMessage = null;
        PresetTriggerHotkey = null;

        if (_selectedFavourite is not null)
        {
            _selectedFavourite.CustomTriggerHotkey = null;
            _selectedFavourite.RefreshTriggerDisplay(_triggerHotkey.DisplayName);
            RebuildSelectedFavouriteDetails();
        }

        SyncCustomHotkeysToHook();
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void HandleCapturedKey(KeyAssignmentRole role, KeyBinding captured)
    {
        _activeCaptureRole = null;
        NotifyCaptureProperties();

        if (role == KeyAssignmentRole.PresetTriggerHotkey)
        {
            KeyBinding? targetToCheck = null;
            if (_selectedFavourite is { Kind: FavouriteKind.KeyOnly or FavouriteKind.SpamPreset })
            {
                targetToCheck = _selectedFavourite.TargetKey ?? _targetKey;
            }
            else if (_selectedFavourite is null && ActiveMode == AppWorkMode.Spammer)
            {
                targetToCheck = _targetKey;
            }

            var (presetValid, presetError) = KeyConflictValidator.ValidatePresetTrigger(
                captured,
                targetToCheck,
                _emergencyStopHotkey);

            if (!presetValid)
            {
                ValidationMessage = presetError;
                return;
            }

            ValidationMessage = null;
            PresetTriggerHotkey = captured;

            if (_selectedFavourite is not null)
            {
                _selectedFavourite.CustomTriggerHotkey = captured;
                _selectedFavourite.RefreshTriggerDisplay(_triggerHotkey.DisplayName);
                RebuildSelectedFavouriteDetails();
            }

            SyncCustomHotkeysToHook();
            NotifyStatusProperties();
            SaveSettingsNow();
            return;
        }

        if (role is KeyAssignmentRole.RecordToggleHotkey or KeyAssignmentRole.RecordPauseHotkey)
        {
            var otherRecording = role == KeyAssignmentRole.RecordToggleHotkey
                ? _recordPauseHotkey
                : _recordToggleHotkey;
            var (recValid, recError) = KeyConflictValidator.ValidateRecordingHotkey(
                role,
                captured,
                _targetKey,
                _triggerHotkey,
                _emergencyStopHotkey,
                otherRecording);

            if (!recValid)
            {
                ValidationMessage = recError;
                return;
            }

            ValidationMessage = null;
            if (role == KeyAssignmentRole.RecordToggleHotkey)
            {
                _recordToggleHotkeyExplicitlyCleared = false;
                RecordToggleHotkey = captured;
            }
            else
            {
                _recordPauseHotkeyExplicitlyCleared = false;
                RecordPauseHotkey = captured;
            }

            _keyboardHook.UpdateRecordingHotkeys(_recordToggleHotkey, _recordPauseHotkey);
            NotifyStatusProperties();
            SaveSettingsNow();
            return;
        }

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
                RefreshAllFavouriteTriggerBadges();
                SyncCustomHotkeysToHook();
                break;
            case KeyAssignmentRole.EmergencyStopHotkey:
                EmergencyStopHotkey = captured;
                _keyboardHook.UpdateHotkeys(_triggerHotkey, _emergencyStopHotkey);
                RefreshAllFavouriteTriggerBadges();
                SyncCustomHotkeysToHook();
                break;
        }

        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void RebuildSelectedFavouriteDetails()
    {
        if (_selectedFavourite is null)
        {
            return;
        }

        var linkedMacro = _selectedFavourite.Kind == FavouriteKind.Macro && !string.IsNullOrWhiteSpace(_selectedFavourite.MacroId)
            ? SavedMacros.FirstOrDefault(m => m.Id == _selectedFavourite.MacroId)
            : null;
        SelectedPresetDetails = PresetDetailFormatter.BuildDetails(_selectedFavourite, linkedMacro, _replayMouseAtRecordedPosition);
    }

    private void ClearRecordToggleHotkey()
    {
        _recordToggleHotkeyExplicitlyCleared = true;
        RecordToggleHotkey = null;
        _keyboardHook.UpdateRecordingHotkeys(_recordToggleHotkey, _recordPauseHotkey);
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void ClearRecordPauseHotkey()
    {
        _recordPauseHotkeyExplicitlyCleared = true;
        RecordPauseHotkey = null;
        _keyboardHook.UpdateRecordingHotkeys(_recordToggleHotkey, _recordPauseHotkey);
        NotifyStatusProperties();
        SaveSettingsNow();
    }

    private void OnRecordToggleHotkeyPressed()
    {
        ToggleRecord();
    }

    private void OnRecordPauseHotkeyPressed()
    {
        TogglePauseRecording();
    }

    private void OnPhysicalKeyEvent(KeyBinding key, bool isKeyDown, long timestampTicks)
    {
        _macroRecorder.RecordPhysicalKey(key, isKeyDown, timestampTicks);
    }

    private void OnPhysicalMouseEvent(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks)
    {
        _macroRecorder.RecordPhysicalMouse(button, isDown, x, y, timestampTicks);
    }

    private void OnPhysicalMouseMoveEvent(int x, int y, long timestampTicks)
    {
        _macroRecorder.RecordPhysicalMouseMove(x, y, timestampTicks);
    }

    private void OnPhysicalMouseWheelEvent(int delta, bool isHorizontal, int x, int y, long timestampTicks)
    {
        _macroRecorder.RecordPhysicalMouseWheel(delta, isHorizontal, x, y, timestampTicks);
    }

    private void OnTriggerHotkeyPressed()
    {
        HandleTriggerKey(_triggerHotkey);
    }

    private void OnCustomHotkeyPressed(KeyBinding key)
    {
        HandleTriggerKey(key);
    }

    private void HandleTriggerKey(KeyBinding pressedKey)
    {
        if (_isResolvingOverlap)
        {
            return;
        }

        if (IsCapturingAny)
        {
            CancelCapture();
        }

        if (IsPickingMousePosition)
        {
            CancelMousePositionPick();
        }

        if (_macroRecorder.IsRecording || _isRecordingCountdownActive)
        {
            if (pressedKey.MatchesPhysicalKey(_triggerHotkey))
            {
                StopMacroRecording();
                if (_soundOnToggle)
                {
                    _soundFeedback.PlayStopCue();
                }
            }
            return;
        }

        var matchingActiveFavourites = Favourites
            .Where(f => f.IsSelected && (f.CustomTriggerHotkey ?? _triggerHotkey).MatchesPhysicalKey(pressedKey))
            .ToList();

        if (matchingActiveFavourites.Count > 0)
        {
            var runningMatches = matchingActiveFavourites
                .Where(f => _runningFavourites.ContainsKey(f.Id))
                .ToList();

            if (runningMatches.Count > 0)
            {
                foreach (var fav in runningMatches)
                {
                    StopEngineForFavourite(fav.Id);
                }

                RefreshRunningFavouriteFlags();
                if (_soundOnToggle)
                {
                    _soundFeedback.PlayStopCue();
                }

                NotifyStatusProperties();
                return;
            }

            StartFavouritesWithOverlapCheck(matchingActiveFavourites);
            return;
        }

        if (!Favourites.Any(f => f.IsSelected))
        {
            var effectiveAdHocTrigger = _presetTriggerHotkey ?? _triggerHotkey;
            if (pressedKey.MatchesPhysicalKey(effectiveAdHocTrigger))
            {
                ToggleStartStop();
            }
        }
    }

    private bool StartFavouritesWithOverlapCheck(List<FavouriteItem> candidates)
    {
        var pending = candidates.ToList();
        var selectionChanged = false;

        while (true)
        {
            PresetOverlapConflict? foundConflict = null;
            var acceptedSoFar = new List<FavouriteItem>();

            foreach (var candidate in pending)
            {
                var compareAgainst = new List<FavouriteItem>(acceptedSoFar);
                var seenIds = new HashSet<string>(compareAgainst.Select(f => f.Id), StringComparer.Ordinal);
                foreach (var slot in _runningFavourites.Values)
                {
                    if (seenIds.Add(slot.Favourite.Id))
                    {
                        compareAgainst.Add(slot.Favourite);
                    }
                }

                foundConflict = PresetOverlapDetector.FindConflict(
                    compareAgainst,
                    candidate,
                    SavedMacros,
                    "Cannot start overlapping presets at the same time.");

                if (foundConflict is not null)
                {
                    break;
                }

                acceptedSoFar.Add(candidate);
            }

            if (foundConflict is null)
            {
                break;
            }

            var choice = PromptOverlapResolution(foundConflict);
            switch (choice)
            {
                case PresetOverlapChoice.KeepExisting:
                    foundConflict.IncomingPreset.IsSelected = false;
                    pending.RemoveAll(f => f.Id == foundConflict.IncomingPreset.Id);
                    selectionChanged = true;
                    break;

                case PresetOverlapChoice.KeepIncoming:
                    foreach (var ex in foundConflict.ExistingPresets)
                    {
                        StopEngineForFavourite(ex.Id);
                        ex.IsSelected = false;
                        pending.RemoveAll(f => f.Id == ex.Id);
                    }
                    selectionChanged = true;
                    break;

                case PresetOverlapChoice.KeepNone:
                    foreach (var ex in foundConflict.ExistingPresets)
                    {
                        StopEngineForFavourite(ex.Id);
                        ex.IsSelected = false;
                        pending.RemoveAll(f => f.Id == ex.Id);
                    }
                    foundConflict.IncomingPreset.IsSelected = false;
                    pending.RemoveAll(f => f.Id == foundConflict.IncomingPreset.Id);
                    selectionChanged = true;
                    break;

                default:
                    ValidationMessage = FormatOverlapBlockedMessage(foundConflict);
                    RefreshRunningFavouriteFlags();
                    NotifyStatusProperties();
                    return false;
            }
        }

        if (selectionChanged)
        {
            if (_selectedFavourite is not { IsSelected: true })
            {
                RecomputeSelectedFavouriteAfterDeselect();
            }

            SyncCustomHotkeysToHook();
            NotifyMultiSelectProperties();
            SaveSettingsNow();
        }

        var startedAny = false;
        foreach (var fav in pending)
        {
            if (TryStartFavourite(fav))
            {
                startedAny = true;
            }
        }

        RefreshRunningFavouriteFlags();
        if (startedAny && _soundOnToggle)
        {
            _soundFeedback.PlayStartCue();
        }

        NotifyStatusProperties();
        return startedAny;
    }

    private bool TryStartFavourite(FavouriteItem fav)
    {
        if (_runningFavourites.ContainsKey(fav.Id))
        {
            return false;
        }

        switch (fav.Kind)
        {
            case FavouriteKind.KeyOnly:
            case FavouriteKind.SpamPreset:
            {
                var kbConfig = BuildSpamConfigFromFavourite(fav);
                if (kbConfig is null)
                {
                    return false;
                }

                var engine = AcquireSpamEngine(out var owns);
                if (engine is null)
                {
                    return false;
                }

                var slot = new RunningFavouriteSlot
                {
                    Favourite = fav,
                    SpamEngine = engine,
                    OwnsEngineInstance = owns
                };

                if (owns)
                {
                    slot.StateChangedHandler = () => OnAnyEngineStateChanged();
                    slot.CountChangedHandler = count =>
                    {
                        slot.LastCount = count;
                        _dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(ActivityCounterLabel)));
                    };
                    engine.StateChanged += slot.StateChangedHandler;
                    engine.PressCountChanged += slot.CountChangedHandler;
                }

                ValidationMessage = null;
                _runningFavourites[fav.Id] = slot;
                engine.Start(kbConfig);
                return true;
            }

            case FavouriteKind.MousePreset:
            {
                var mouseConfig = BuildMouseSpamConfigFromFavourite(fav);
                if (mouseConfig is null)
                {
                    return false;
                }

                var engine = AcquireMouseEngine(out var owns);
                if (engine is null)
                {
                    return false;
                }

                var slot = new RunningFavouriteSlot
                {
                    Favourite = fav,
                    MouseEngine = engine,
                    OwnsEngineInstance = owns
                };

                if (owns)
                {
                    slot.StateChangedHandler = () => OnAnyEngineStateChanged();
                    slot.CountChangedHandler = count =>
                    {
                        slot.LastCount = count;
                        _dispatcher.BeginInvoke(() => OnPropertyChanged(nameof(ActivityCounterLabel)));
                    };
                    engine.StateChanged += slot.StateChangedHandler;
                    engine.ClickCountChanged += slot.CountChangedHandler;
                }

                ValidationMessage = null;
                _runningFavourites[fav.Id] = slot;
                engine.Start(mouseConfig);
                return true;
            }

            case FavouriteKind.Macro:
            {
                var macro = SavedMacros.FirstOrDefault(m => m.Id == fav.MacroId);
                if (macro is null)
                {
                    ValidationMessage = $"Macro for favourite '{fav.Name}' no longer exists.";
                    return false;
                }

                var targetWindow = ResolveTargetWindowForExecution();
                if (_onlyWhenWindowFocused && targetWindow is null)
                {
                    ValidationMessage = "Select a target window or uncheck 'Only send when selected window is focused'.";
                    return false;
                }

                var engine = AcquireMacroEngine(out var owns);
                if (engine is null)
                {
                    return false;
                }

                var mode = fav.MacroPlaybackMode ?? macro.DefaultPlaybackMode;
                var repeatCount = Math.Max(1, fav.MacroRepeatCount ?? macro.DefaultRepeatCount);
                var speed = fav.MacroPlaybackSpeed ?? macro.DefaultPlaybackSpeed;
                var slot = new RunningFavouriteSlot
                {
                    Favourite = fav,
                    MacroEngine = engine,
                    OwnsEngineInstance = owns,
                    LastIteration = 0,
                    LastTotalIterations = mode switch
                    {
                        MacroPlaybackMode.Once => 1,
                        MacroPlaybackMode.RepeatCount => repeatCount,
                        _ => null
                    }
                };

                if (owns)
                {
                    slot.StateChangedHandler = () => OnAnyEngineStateChanged();
                    slot.IterationChangedHandler = (current, total) =>
                    {
                        slot.LastIteration = current;
                        slot.LastTotalIterations = total;
                        _dispatcher.BeginInvoke(NotifyStatusProperties);
                    };
                    engine.StateChanged += slot.StateChangedHandler;
                    engine.IterationChanged += slot.IterationChangedHandler;
                }

                ValidationMessage = null;
                _runningFavourites[fav.Id] = slot;
                engine.Start(new MacroPlaybackConfig(
                    macro,
                    mode,
                    repeatCount,
                    _onlyWhenWindowFocused,
                    targetWindow,
                    _replayMouseAtRecordedPosition,
                    speed));
                return true;
            }

            default:
                return false;
        }
    }

    private SpamConfig? BuildSpamConfigFromFavourite(FavouriteItem fav)
    {
        if (fav.TargetKey is null)
        {
            ValidationMessage = $"Favourite '{fav.Name}' does not have a valid target key.";
            return null;
        }

        var (onlyFocused, targetWindow) = ResolveWindowForFavourite(fav);
        if (onlyFocused && targetWindow is null)
        {
            ValidationMessage = "Select a target window or uncheck 'Only send when selected window is focused'.";
            return null;
        }

        if (fav.Kind == FavouriteKind.KeyOnly)
        {
            return new SpamConfig(
                fav.TargetKey,
                EffectiveIntervalMs,
                _randomOffsetEnabled,
                ParseNonNegativeInt(_randomOffsetMsText),
                onlyFocused,
                targetWindow,
                _keyboardHoldMode);
        }

        var effectiveMs = IntervalCalculator.CalculateEffectiveIntervalMs(fav.Minutes, fav.Seconds, fav.Milliseconds);
        return new SpamConfig(
            fav.TargetKey,
            effectiveMs,
            fav.RandomOffsetEnabled,
            fav.RandomOffsetMs,
            onlyFocused,
            targetWindow,
            fav.HoldKey);
    }

    private MouseSpamConfig? BuildMouseSpamConfigFromFavourite(FavouriteItem fav)
    {
        if (!fav.MouseButton.HasValue)
        {
            ValidationMessage = $"Mouse favourite '{fav.Name}' does not specify a mouse button.";
            return null;
        }

        var (onlyFocused, targetWindow) = ResolveWindowForFavourite(fav);
        if (onlyFocused && targetWindow is null)
        {
            ValidationMessage = "Select a target window or uncheck 'Only send when selected window is focused'.";
            return null;
        }

        var effectiveMs = IntervalCalculator.CalculateEffectiveIntervalMs(fav.Minutes, fav.Seconds, fav.Milliseconds);
        return new MouseSpamConfig(
            fav.MouseButton.Value,
            fav.MouseClickType ?? MouseClickType.Single,
            fav.UseFixedMousePosition,
            fav.FixedMouseX,
            fav.FixedMouseY,
            effectiveMs,
            fav.RandomOffsetEnabled,
            fav.RandomOffsetMs,
            onlyFocused,
            targetWindow);
    }

    private (bool OnlyWhenFocused, WindowInfo? TargetWindow) ResolveWindowForFavourite(FavouriteItem fav)
    {
        var onlyFocused = fav.Kind == FavouriteKind.KeyOnly ? _onlyWhenWindowFocused : fav.OnlyWhenWindowFocused;
        if (!onlyFocused)
        {
            return (false, null);
        }

        var processName = fav.Kind == FavouriteKind.KeyOnly
            ? (_selectedWindow?.ProcessName ?? _savedTargetWindowProcessName)
            : fav.TargetWindowProcessName;

        var titleRule = _activeSection == AppSection.FocusedApps
            ? _activeAssociation?.WindowTitleContains
            : null;

        if (!string.IsNullOrWhiteSpace(processName))
        {
            var matched = OpenWindows.FirstOrDefault(w =>
                string.Equals(w.ProcessName, processName, StringComparison.OrdinalIgnoreCase));
            if (matched is not null)
            {
                return (true, string.IsNullOrWhiteSpace(titleRule) ? matched : matched with { RequiredTitleContains = titleRule });
            }

            return (true, new WindowInfo(IntPtr.Zero, processName, processName, 0, titleRule));
        }

        return (true, ResolveTargetWindowForExecution());
    }

    private void OnEmergencyStopHotkeyPressed()
    {
        ExecuteEmergencyStop();
    }

    private void OnEngineStateChanged()
    {
        OnAnyEngineStateChanged();
    }

    private void OnAnyEngineStateChanged()
    {
        _dispatcher.BeginInvoke(() =>
        {
            var finishedSlots = _runningFavourites.Values.Where(s => !s.IsActive).ToList();
            foreach (var slot in finishedSlots)
            {
                _runningFavourites.Remove(slot.Favourite.Id);
                DetachAndDisposeIfOwned(slot);
            }

            RefreshRunningFavouriteFlags();
            NotifyStatusProperties();
        });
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
            OnPropertyChanged(nameof(RecordingOverlayCounterText));
            OnPropertyChanged(nameof(ActivityCounterLabel));
        });
    }

    private void OnMacroPlaybackStateChanged()
    {
        OnAnyEngineStateChanged();
    }

    private void OnMacroPlaybackIterationChanged(int currentIteration, int? totalIterations)
    {
        _dispatcher.BeginInvoke(() =>
        {
            _playbackIteration = currentIteration;
            _playbackTotalIterations = totalIterations;

            var primarySlot = _runningFavourites.Values.FirstOrDefault(s => ReferenceEquals(s.MacroEngine, _macroPlayback));
            if (primarySlot is not null)
            {
                primarySlot.LastIteration = currentIteration;
                primarySlot.LastTotalIterations = totalIterations;
            }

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
            if (_activeSection == AppSection.FocusedApps && _activeProfile is not null)
            {
                RefreshShareCodePreview();
            }
        }
        catch
        {
            // Do not crash input loop if disk write fails transiently.
        }
    }

    private AppSettings BuildAppSettingsSnapshot()
    {
        FlushActiveConfigFromUi();

        var settings = new AppSettings
        {
            SchemaVersion = 2,
            TriggerHotkey = _triggerHotkey,
            EmergencyStopHotkey = _emergencyStopHotkey,
            RecordToggleHotkey = _recordToggleHotkey,
            RecordPauseHotkey = _recordPauseHotkey,
            RecordToggleHotkeyExplicitlyCleared = _recordToggleHotkeyExplicitlyCleared,
            RecordPauseHotkeyExplicitlyCleared = _recordPauseHotkeyExplicitlyCleared,
            SoundOnToggle = _soundOnToggle,
            MinimizeToTray = _minimizeToTray,
            ActiveThemeId = _activeThemeId,
            CustomThemes = _customThemes.Select(t => t.Clone()).ToList()
        };

        settings.ApplyGeneralConfiguration(_generalConfig);
        _profileManager.WriteToSettings(settings);
        return settings;
    }

    private void PushLiveConfigIfRunning()
    {
        if (_spamEngine.IsRunning && _runningFavourites.Count == 0)
        {
            _spamEngine.UpdateConfig(BuildSpamConfig());
        }
    }

    private void PushLiveMouseConfigIfRunning()
    {
        if (_mouseSpamEngine.IsRunning && _runningFavourites.Count == 0)
        {
            _mouseSpamEngine.UpdateConfig(BuildMouseSpamConfig());
        }
    }

    private WindowInfo? ResolveTargetWindowForExecution()
    {
        var titleRule = _activeSection == AppSection.FocusedApps
            ? _activeAssociation?.WindowTitleContains
            : null;

        if (_selectedWindow is not null)
        {
            return string.IsNullOrWhiteSpace(titleRule)
                ? _selectedWindow
                : _selectedWindow with { RequiredTitleContains = titleRule };
        }

        if (_activeSection == AppSection.FocusedApps)
        {
            var platform = _selectedProfileItem?.Platform ?? ActiveDetectedPlatform;
            if (platform is not null)
            {
                return new WindowInfo(IntPtr.Zero, platform.DisplayName, platform.ProcessName, 0, titleRule);
            }

            if (_detectedApp is not null)
            {
                return new WindowInfo(_detectedApp.WindowHandle, _detectedApp.DisplayName, _detectedApp.ProcessName, _detectedApp.ProcessId, titleRule);
            }
        }

        return null;
    }

    private SpamConfig BuildSpamConfig() => new(
        _targetKey,
        EffectiveIntervalMs,
        _randomOffsetEnabled,
        ParseNonNegativeInt(_randomOffsetMsText),
        _onlyWhenWindowFocused,
        ResolveTargetWindowForExecution(),
        _keyboardHoldMode);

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
        ResolveTargetWindowForExecution());

    private void ValidateFocusSelection()
    {
        if (_onlyWhenWindowFocused && ResolveTargetWindowForExecution() is null)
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
        OnPropertyChanged(nameof(IsCapturingRecordToggle));
        OnPropertyChanged(nameof(IsCapturingRecordPause));
        OnPropertyChanged(nameof(IsCapturingPresetTrigger));
        OnPropertyChanged(nameof(IsCapturingAny));
        OnPropertyChanged(nameof(SetTargetKeyButtonText));
        OnPropertyChanged(nameof(RebindTriggerButtonText));
        OnPropertyChanged(nameof(RebindEmergencyButtonText));
        OnPropertyChanged(nameof(RebindRecordToggleButtonText));
        OnPropertyChanged(nameof(RebindRecordPauseButtonText));
        OnPropertyChanged(nameof(SetPresetTriggerButtonText));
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
        OnPropertyChanged(nameof(IsFilteredFavouritesEmpty));
        OnPropertyChanged(nameof(FavouritesCountLabel));
        OnPropertyChanged(nameof(GeneralFavouritesCount));
        OnPropertyChanged(nameof(HasGeneralFavourites));
        OnPropertyChanged(nameof(CanImportFromGeneralIntoEmptyState));
    }

    private void NotifyMultiSelectProperties()
    {
        OnPropertyChanged(nameof(ActiveFavouritesCount));
        OnPropertyChanged(nameof(MultiSelectButtonText));
    }

    private void RefreshFilteredFavourites()
    {
        FilteredFavourites.Clear();
        foreach (var fav in Favourites)
        {
            var include = _activeFavouriteFilter switch
            {
                FavouriteFilterKind.Keyboard => fav.Kind is FavouriteKind.SpamPreset or FavouriteKind.KeyOnly,
                FavouriteFilterKind.Mouse => fav.Kind == FavouriteKind.MousePreset,
                FavouriteFilterKind.Macro => fav.Kind == FavouriteKind.Macro,
                _ => true
            };

            if (include)
            {
                FilteredFavourites.Add(fav);
            }
        }

        OnPropertyChanged(nameof(IsFilteredFavouritesEmpty));
        OnPropertyChanged(nameof(FavouritesFilterEmptyMessage));
    }

    private void RefreshAllFavouriteTriggerBadges()
    {
        var globalDisplay = _triggerHotkey.DisplayName;
        foreach (var fav in Favourites)
        {
            fav.RefreshTriggerDisplay(globalDisplay);
        }
    }

    private void RefreshRunningFavouriteFlags()
    {
        foreach (var fav in Favourites)
        {
            fav.IsRunning = _runningFavourites.ContainsKey(fav.Id);
        }
    }

    private void SyncCustomHotkeysToHook()
    {
        var customKeys = new List<KeyBinding>();
        foreach (var fav in Favourites)
        {
            if (fav.IsSelected && fav.CustomTriggerHotkey is not null)
            {
                customKeys.Add(fav.CustomTriggerHotkey);
            }
        }

        if (_presetTriggerHotkey is not null)
        {
            customKeys.Add(_presetTriggerHotkey);
        }

        _keyboardHook.UpdateCustomHotkeys(customKeys);
    }

    private void NotifyRecordingProperties()
    {
        OnPropertyChanged(nameof(IsRecording));
        OnPropertyChanged(nameof(IsRecordingPaused));
        OnPropertyChanged(nameof(IsRecordingCountdownActive));
        OnPropertyChanged(nameof(RecordingCountdownSeconds));
        OnPropertyChanged(nameof(CanPauseRecording));
        OnPropertyChanged(nameof(IsRecordingWarningState));
        OnPropertyChanged(nameof(PauseResumeButtonText));
        OnPropertyChanged(nameof(HasRecordedDraft));
        OnPropertyChanged(nameof(RecordButtonText));
        OnPropertyChanged(nameof(RecordingStatusText));
        OnPropertyChanged(nameof(RecordingOverlayStatusText));
        OnPropertyChanged(nameof(RecordingOverlayModeBadge));
        OnPropertyChanged(nameof(RecordingOverlayHotkeyHint));
        OnPropertyChanged(nameof(RecordingOverlayCounterText));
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

        _recordingCountdownTimer.Stop();
        _recordingCountdownTimer.Tick -= OnRecordingCountdownTick;
        _isRecordingCountdownActive = false;

        _keyboardHook.SetRecordingActive(false);
        _mouseHook.SetTrackMouseMove(false);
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
        _keyboardHook.RecordTogglePressed -= OnRecordToggleHotkeyPressed;
        _keyboardHook.RecordPausePressed -= OnRecordPauseHotkeyPressed;
        _keyboardHook.CustomHotkeyPressed -= OnCustomHotkeyPressed;
        _keyboardHook.PhysicalKeyEvent -= OnPhysicalKeyEvent;
        _mouseHook.PhysicalMouseEvent -= OnPhysicalMouseEvent;
        _mouseHook.PhysicalMouseMoveEvent -= OnPhysicalMouseMoveEvent;
        _mouseHook.PhysicalMouseWheelEvent -= OnPhysicalMouseWheelEvent;
        _applicationDetection.ForegroundAppChanged -= OnForegroundAppChanged;

        _applicationDetection.Dispose();
        foreach (var slot in _runningFavourites.Values.ToList())
        {
            StopAndCleanupSlot(slot, isEmergency: true);
        }
        _spamEngine.Dispose();
        _mouseSpamEngine.Dispose();
        _macroPlayback.Dispose();
        _inputSender?.ReleaseAllHeldKeys();
        _keyboardHook.Dispose();
        _mouseHook.Dispose();
    }
}
