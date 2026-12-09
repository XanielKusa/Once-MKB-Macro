using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

public interface IInputSenderService
{
    void SendKeyDown(KeyBinding key);
    void SendKeyUp(KeyBinding key);
    void SendMouseDown(MouseButtonKind button);
    void SendMouseUp(MouseButtonKind button);
    void MoveCursor(int x, int y);
    void ReleaseAllHeldKeys();
}

public interface IWindowFocusService
{
    IReadOnlyList<WindowInfo> GetOpenWindows();
    bool IsTargetWindowFocused(WindowInfo? target);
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
    event Action<KeyBinding, bool, long>? PhysicalKeyEvent;

    void Install();
    void UpdateHotkeys(KeyBinding triggerHotkey, KeyBinding emergencyStopHotkey);
    void StartCapture(Action<KeyBinding> onCaptured);
    void CancelCapture();
    void SetRecordingActive(bool isRecording);
}

public interface IGlobalMouseHookService : IDisposable
{
    event Action<MouseButtonKind, bool, int, int, long>? PhysicalMouseEvent;

    void SetRecordingActive(bool isRecording);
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
    int RecordedEventCount { get; }

    void StartRecording();
    void RecordPhysicalKey(KeyBinding key, bool isKeyDown, long timestampTicks);
    void RecordPhysicalMouse(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks);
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
