using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

public readonly record struct WindowBounds(int Left, int Top, int Width, int Height);

public interface IInputSenderService
{
    void SendKeyDown(KeyBinding key);
    void SendKeyUp(KeyBinding key);
    void SendMouseDown(MouseButtonKind button);
    void SendMouseUp(MouseButtonKind button);
    void SendMouseWheel(int delta, bool isHorizontal = false);
    void MoveCursor(int x, int y);
    void ReleaseAllHeldKeys();
}

public interface IWindowFocusService
{
    IReadOnlyList<WindowInfo> GetOpenWindows();
    bool IsTargetWindowFocused(WindowInfo? target);
    WindowBounds? GetWindowBounds(WindowInfo? target);
    WindowBounds? GetForegroundWindowBounds(out string? processName);
}

public interface ISoundFeedbackService
{
    void PlayStartCue();
    void PlayStopCue();
    void PlayEmergencyStopCue();
}

public interface IGlobalKeyboardHookService : IDisposable
{
    event Action? TriggerPressed;
    event Action? EmergencyStopPressed;
    event Action? RecordTogglePressed;
    event Action? RecordPausePressed;
    event Action<KeyBinding>? CustomHotkeyPressed;
    event Action<KeyBinding, bool, long>? PhysicalKeyEvent;

    void Install();
    void UpdateHotkeys(KeyBinding triggerHotkey, KeyBinding emergencyStopHotkey);
    void UpdateRecordingHotkeys(KeyBinding? recordToggleHotkey, KeyBinding? recordPauseHotkey);
    void UpdateCustomHotkeys(IEnumerable<KeyBinding> customHotkeys);
    void StartCapture(Action<KeyBinding> onCaptured);
    void CancelCapture();
    void SetRecordingActive(bool isRecording);
}

public interface IGlobalMouseHookService : IDisposable
{
    event Action<MouseButtonKind, bool, int, int, long>? PhysicalMouseEvent;
    event Action<int, int, long>? PhysicalMouseMoveEvent;
    event Action<int, bool, int, int, long>? PhysicalMouseWheelEvent;

    void SetRecordingActive(bool isRecording);
    void SetTrackMouseMove(bool trackMove);
    void StartPositionPick(Action<int, int> onPicked);
    void CancelPositionPick();
}

public interface ISpamEngineService : IDisposable
{
    event Action? StateChanged;
    event Action<long>? PressCountChanged;

    bool IsRunning { get; }
    bool IsPausedForFocus { get; }
    long PressCount { get; }

    void Start(SpamConfig config);
    void Stop(bool isEmergency = false);
    void UpdateConfig(SpamConfig config);
}

public interface IMouseSpamEngineService : IDisposable
{
    event Action? StateChanged;
    event Action<long>? ClickCountChanged;

    bool IsRunning { get; }
    bool IsPausedForFocus { get; }
    long ClickCount { get; }

    void Start(MouseSpamConfig config);
    void Stop(bool isEmergency = false);
    void UpdateConfig(MouseSpamConfig config);
}

public interface IMacroRecorderService
{
    event Action? StateChanged;
    event Action<int, long>? ProgressChanged;

    bool IsRecording { get; }
    bool IsPaused { get; }
    int RecordedEventCount { get; }

    void StartRecording();
    void StartRecording(MacroRecordingOptions options);
    void PauseRecording();
    void ResumeRecording();
    void RecordPhysicalKey(KeyBinding key, bool isKeyDown, long timestampTicks);
    void RecordPhysicalMouse(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks);
    void RecordPhysicalMouseMove(int x, int y, long timestampTicks);
    void RecordPhysicalMouseWheel(int delta, bool isHorizontal, int x, int y, long timestampTicks);
    IReadOnlyList<MacroEvent> StopRecording();
}

public interface IMacroPlaybackService : IDisposable
{
    event Action? StateChanged;
    event Action<int, int?>? IterationChanged;

    bool IsPlaying { get; }
    bool IsPausedForFocus { get; }
    int CurrentIteration { get; }
    int? TotalIterations { get; }

    void Start(MacroPlaybackConfig config);
    void Stop(bool isEmergency = false);
}

public interface ISettingsStoreService
{
    string SettingsFilePath { get; }
    AppSettings Load();
    void Save(AppSettings settings);
}

public interface IChangelogService
{
    string ReleasesWebUrl { get; }
    Task<ChangelogFetchResult> FetchReleasesAsync(CancellationToken cancellationToken = default);
}

public interface IApplicationDetectionService : IDisposable
{
    event Action<DetectedAppInfo?>? ForegroundAppChanged;

    DetectedAppInfo? CurrentExternalApp { get; }

    void Start();
    void Stop();
    DetectedAppInfo? RefreshNow();
    IReadOnlyList<DetectedAppInfo> GetRunningApplications();
}

public interface IIconService
{
    string IconCacheDirectory { get; }

    string? EnsureNativeAppIconCached(string? executablePath, IntPtr windowHandle = default);
    string? ImportCustomIconFile(string sourceImagePath);
    string? SavePngBytesToCache(byte[] pngBytes, string prefix = "embedded");
    Task<string?> DownloadAndCacheIconAsync(string imageUrl, CancellationToken cancellationToken = default);
    byte[]? TryReadCachedIconBytes(string? cachedFileName);
    byte[]? ComposeOverlayPngBytes(byte[] mainIconPng, byte[] platformIconPng, int outputSize = 128);
    byte[]? CreateShareIconPngBytes(string? cachedFileName, int maxBytes = 24576);
    System.Windows.Media.ImageSource? LoadDisplayIcon(
        string? gameIconFileName,
        string? platformIconFileName,
        bool usePlatformOverlay);
    System.Windows.Media.ImageSource? LoadIconFromBytes(byte[]? pngBytes);
}

public interface IProfileManagerService
{
    IReadOnlyList<PlatformDefinition> Platforms { get; }
    IReadOnlyList<GameProfile> Profiles { get; }
    IReadOnlyList<ProfilePlatformAssociation> Associations { get; }

    void LoadFromSettings(AppSettings settings);
    void WriteToSettings(AppSettings settings);

    PlatformDefinition GetOrRegisterPlatform(DetectedAppInfo app, string? cachedIconFileName = null);
    ProfileMatchResult ResolveMatchesForApp(DetectedAppInfo? app);

    GameProfile CreateProfile(
        string name,
        PlatformDefinition? platform,
        ProfileIconInfo icon,
        string? windowTitleContains,
        bool usePlatformOverlay,
        PresetConfiguration? initialConfig = null,
        bool isSessionOnly = false,
        string? notes = null,
        string? sourceAttribution = null);

    ProfilePlatformAssociation LinkProfileToPlatform(
        string profileId,
        PlatformDefinition platform,
        string? windowTitleContains,
        bool usePlatformOverlay);

    GameProfile ForkProfileForPlatform(
        string existingProfileId,
        PlatformDefinition platform,
        string? newName = null);

    void SaveSessionProfilePermanently(string profileId);
    void UpdateProfileMetadata(string profileId, string newName, ProfileIconInfo newIcon, string? notes = null);
    void UpdateAssociation(string associationId, string? windowTitleContains, bool usePlatformOverlay);
    void UnlinkAssociation(string associationId);
    void DeleteProfile(string profileId);

    int GetLinkedPlatformCount(string profileId);
    IReadOnlyList<PlatformDefinition> GetLinkedPlatforms(string profileId);
}

public interface IOnlineGameSearchService
{
    Task<OnlineGameSearchResponse> SearchGamesAsync(string query, CancellationToken cancellationToken = default);
}

public interface IOnlinePresetSuggestionService
{
    Task<OnlineSuggestionsResponse> GetSuggestionsAsync(string gameName, CancellationToken cancellationToken = default);
}

public interface IPresetShareService
{
    PresetShareEncodeResult ExportProfile(
        GameProfile profile,
        string? suggestedPlatformName = null,
        string? suggestedTitleRule = null,
        byte[]? iconPngBytes = null);

    PresetShareDecodeResult ImportCode(string? rawCode);
    string CreateShortPreview(string fullCode);
}

public interface IThemeService
{
    IReadOnlyList<ThemeDefinition> GetBuiltInThemes();
    ThemeDefinition ResolveTheme(string? themeId, IEnumerable<ThemeDefinition>? customThemes);
    void ApplyThemeToApplication(ThemeDefinition theme);
    string BuildAiThemePrompt(ThemeDefinition? referenceTheme = null);
    ThemeParseResult ParseAiThemeResponse(string rawText, ThemePalette fallbackBasePalette);
}
