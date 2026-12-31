using System.Diagnostics;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Replays recorded keyboard macros once, N times, or in a loop with optional window-focus
/// gating and guaranteed release of all held keys on stop or disposal.
/// </summary>
public sealed class MacroPlaybackService : IMacroPlaybackService
{
    private const int MinimumLoopCycleMs = 20;

    private readonly IInputSenderService _inputSender;
    private readonly IWindowFocusService _windowFocus;
    private readonly object _lifecycleLock = new();
    private readonly object _heldLock = new();
    private readonly Dictionary<(ushort ScanCode, bool IsExtended), KeyBinding> _ownedHeldKeys = new();
    private readonly HashSet<MouseButtonKind> _ownedHeldMouseButtons = new();

    private CancellationTokenSource? _cts;
    private Task? _workerTask;
    private bool _isPlaying;
    private bool _isPausedForFocus;
    private int _currentIteration;
    private int? _totalIterations;
    private bool _disposed;

    public event Action? StateChanged;
    public event Action<int, int?>? IterationChanged;

    public bool IsPlaying
    {
        get
        {
            lock (_lifecycleLock)
            {
                return _isPlaying;
            }
        }
    }

    public bool IsPausedForFocus
    {
        get
        {
            lock (_lifecycleLock)
            {
                return _isPausedForFocus;
            }
        }
    }

    public int CurrentIteration
    {
        get
        {
            lock (_lifecycleLock)
            {
                return _currentIteration;
            }
        }
    }

    public int? TotalIterations
    {
        get
        {
            lock (_lifecycleLock)
            {
                return _totalIterations;
            }
        }
    }

    public MacroPlaybackService(IInputSenderService inputSender, IWindowFocusService windowFocus)
    {
        _inputSender = inputSender ?? throw new ArgumentNullException(nameof(inputSender));
        _windowFocus = windowFocus ?? throw new ArgumentNullException(nameof(windowFocus));
    }

    public void Start(MacroPlaybackConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        if (config.Macro.Events.Count == 0)
        {
            return;
        }

        int? totalIterations = config.Mode switch
        {
            MacroPlaybackMode.Once => 1,
            MacroPlaybackMode.RepeatCount => Math.Max(1, config.RepeatCount),
            MacroPlaybackMode.LoopUntilStopped => null,
            _ => 1
        };

        lock (_lifecycleLock)
        {
            if (_disposed || _isPlaying)
            {
                return;
            }

            _isPlaying = true;
            _isPausedForFocus = false;
            _currentIteration = 0;
            _totalIterations = totalIterations;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            var eventsSnapshot = config.Macro.Events.ToList();

            _workerTask = Task.Factory.StartNew(
                () => RunPlaybackLoop(config, eventsSnapshot, totalIterations, token),
                token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        IterationChanged?.Invoke(0, totalIterations);
        StateChanged?.Invoke();
    }

    public void Stop(bool isEmergency = false)
    {
        Task? workerToWait;
        CancellationTokenSource? ctsToDispose;
        bool wasPlaying;

        lock (_lifecycleLock)
        {
            wasPlaying = _isPlaying;
            _isPlaying = false;
            _isPausedForFocus = false;

            ctsToDispose = _cts;
            _cts = null;
            workerToWait = _workerTask;
            _workerTask = null;
        }

        if (ctsToDispose is not null)
        {
            try
            {
                ctsToDispose.Cancel();
            }
            catch
            {
                // Ignore if already disposed.
            }
        }

        if (workerToWait is not null && Task.CurrentId != workerToWait.Id)
        {
            try
            {
                workerToWait.Wait(TimeSpan.FromMilliseconds(500));
            }
            catch
            {
                // Worker cancellation or timeout.
            }
        }

        ctsToDispose?.Dispose();
        ReleaseOwnedInputs();

        if (isEmergency)
        {
            _inputSender.ReleaseAllHeldKeys();
        }

        if (wasPlaying || isEmergency)
        {
            StateChanged?.Invoke();
        }
    }

    private void RunPlaybackLoop(
        MacroPlaybackConfig config,
        List<MacroEvent> events,
        int? totalIterations,
        CancellationToken token)
    {
        var timerPeriodActive = false;

        try
        {
            timerPeriodActive = NativeMethods.timeBeginPeriod(1) == 0;
            var iteration = 0;
            var speed = MacroDefinition.ClampPlaybackSpeed(config.PlaybackSpeed);
            var alwaysMoveForMacro = config.ReplayMousePositions || config.Macro.HasMousePathOrScroll;

            while (!token.IsCancellationRequested)
            {
                if (totalIterations.HasValue && iteration >= totalIterations.Value)
                {
                    break;
                }

                if (!WaitForFocusIfNeeded(config, token))
                {
                    break;
                }

                iteration++;
                SetIteration(iteration, totalIterations);

                var iterationStart = Stopwatch.GetTimestamp();
                var downPositions = new Dictionary<MouseButtonKind, (int X, int Y)>();

                foreach (var ev in events)
                {
                    if (token.IsCancellationRequested)
                    {
                        break;
                    }

                    if (!WaitForFocusIfNeeded(config, token))
                    {
                        break;
                    }

                    if (ev.DelayFromPreviousMs > 0)
                    {
                        var scaledDelayMs = ev.DelayFromPreviousMs / speed;
                        WaitPrecise(scaledDelayMs, token);
                        if (token.IsCancellationRequested)
                        {
                            break;
                        }

                        if (!WaitForFocusIfNeeded(config, token))
                        {
                            break;
                        }
                    }

                    if (ev.InputKind == MacroInputKind.Mouse)
                    {
                        var (tx, ty) = ResolveCoordinates(ev, config);

                        switch (ev.Action)
                        {
                            case MacroKeyAction.Move:
                                _inputSender.MoveCursor(tx, ty);
                                break;

                            case MacroKeyAction.ScrollVertical:
                            case MacroKeyAction.ScrollHorizontal:
                                if (alwaysMoveForMacro || ev.IsWindowRelative)
                                {
                                    _inputSender.MoveCursor(tx, ty);
                                }
                                _inputSender.SendMouseWheel(ev.ScrollDelta, ev.Action == MacroKeyAction.ScrollHorizontal);
                                break;

                            case MacroKeyAction.Down when ev.MouseButton.HasValue:
                                if (alwaysMoveForMacro || ev.IsWindowRelative)
                                {
                                    _inputSender.MoveCursor(tx, ty);
                                }
                                downPositions[ev.MouseButton.Value] = (tx, ty);
                                PressOwnedMouse(ev.MouseButton.Value);
                                break;

                            case MacroKeyAction.Up when ev.MouseButton.HasValue:
                                var movedSinceDown = downPositions.TryGetValue(ev.MouseButton.Value, out var downPt) &&
                                                     (downPt.X != tx || downPt.Y != ty);
                                downPositions.Remove(ev.MouseButton.Value);

                                if (alwaysMoveForMacro || ev.IsWindowRelative || movedSinceDown)
                                {
                                    _inputSender.MoveCursor(tx, ty);
                                }
                                ReleaseOwnedMouse(ev.MouseButton.Value);
                                break;
                        }
                    }
                    else if (ev.Key is not null)
                    {
                        if (ev.Action == MacroKeyAction.Down)
                        {
                            PressOwnedKey(ev.Key);
                        }
                        else
                        {
                            ReleaseOwnedKey(ev.Key);
                        }
                    }
                }

                // Release any unclosed keys at the end of each iteration.
                ReleaseOwnedInputs();

                if (token.IsCancellationRequested)
                {
                    break;
                }

                // Ensure very short/zero-delay macros cannot tight-spin between loop iterations.
                var hasMoreIterations = !totalIterations.HasValue || iteration < totalIterations.Value;
                if (hasMoreIterations)
                {
                    var elapsedMs = Stopwatch.GetElapsedTime(iterationStart).TotalMilliseconds;
                    var minPadding = MinimumLoopCycleMs - elapsedMs;
                    if (minPadding > 0)
                    {
                        WaitPrecise(minPadding, token);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        finally
        {
            ReleaseOwnedInputs();

            if (timerPeriodActive)
            {
                _ = NativeMethods.timeEndPeriod(1);
            }

            bool completedNaturally;
            lock (_lifecycleLock)
            {
                completedNaturally = _isPlaying;
                _isPlaying = false;
                _isPausedForFocus = false;
                _workerTask = null;
            }

            if (completedNaturally)
            {
                StateChanged?.Invoke();
            }
        }
    }

    private (int X, int Y) ResolveCoordinates(MacroEvent ev, MacroPlaybackConfig config)
    {
        if (!ev.IsWindowRelative)
        {
            return (ev.MouseX, ev.MouseY);
        }

        var bounds = _windowFocus.GetWindowBounds(config.TargetWindow);
        return bounds.HasValue
            ? (bounds.Value.Left + ev.MouseX, bounds.Value.Top + ev.MouseY)
            : (ev.MouseX, ev.MouseY);
    }

    private bool WaitForFocusIfNeeded(MacroPlaybackConfig config, CancellationToken token)
    {
        if (!config.OnlyWhenWindowFocused)
        {
            SetPausedForFocus(false);
            return !token.IsCancellationRequested;
        }

        while (!token.IsCancellationRequested &&
               !_windowFocus.IsTargetWindowFocused(config.TargetWindow))
        {
            SetPausedForFocus(true);
            ReleaseOwnedInputs();
            token.WaitHandle.WaitOne(40);
        }

        if (token.IsCancellationRequested)
        {
            return false;
        }

        SetPausedForFocus(false);
        return true;
    }

    private void PressOwnedKey(KeyBinding key)
    {
        lock (_heldLock)
        {
            _ownedHeldKeys[(key.ScanCode, key.IsExtended)] = key;
        }

        _inputSender.SendKeyDown(key);
    }

    private void ReleaseOwnedKey(KeyBinding key)
    {
        lock (_heldLock)
        {
            _ownedHeldKeys.Remove((key.ScanCode, key.IsExtended));
        }

        _inputSender.SendKeyUp(key);
    }

    private void PressOwnedMouse(MouseButtonKind button)
    {
        lock (_heldLock)
        {
            _ownedHeldMouseButtons.Add(button);
        }

        _inputSender.SendMouseDown(button);
    }

    private void ReleaseOwnedMouse(MouseButtonKind button)
    {
        lock (_heldLock)
        {
            _ownedHeldMouseButtons.Remove(button);
        }

        _inputSender.SendMouseUp(button);
    }

    private void ReleaseOwnedInputs()
    {
        List<KeyBinding> keySnapshot;
        List<MouseButtonKind> mouseSnapshot;

        lock (_heldLock)
        {
            keySnapshot = _ownedHeldKeys.Count > 0 ? new List<KeyBinding>(_ownedHeldKeys.Values) : new List<KeyBinding>();
            mouseSnapshot = _ownedHeldMouseButtons.Count > 0 ? new List<MouseButtonKind>(_ownedHeldMouseButtons) : new List<MouseButtonKind>();
            _ownedHeldKeys.Clear();
            _ownedHeldMouseButtons.Clear();
        }

        foreach (var key in keySnapshot)
        {
            _inputSender.SendKeyUp(key);
        }

        foreach (var button in mouseSnapshot)
        {
            _inputSender.SendMouseUp(button);
        }
    }

    private void SetIteration(int iteration, int? total)
    {
        lock (_lifecycleLock)
        {
            _currentIteration = iteration;
        }

        IterationChanged?.Invoke(iteration, total);
    }

    private void SetPausedForFocus(bool paused)
    {
        bool changed;
        lock (_lifecycleLock)
        {
            if (!_isPlaying)
            {
                return;
            }

            changed = _isPausedForFocus != paused;
            _isPausedForFocus = paused;
        }

        if (changed)
        {
            StateChanged?.Invoke();
        }
    }

    private static void WaitPrecise(double targetMs, CancellationToken token)
    {
        if (targetMs <= 0 || token.IsCancellationRequested)
        {
            return;
        }

        var start = Stopwatch.GetTimestamp();

        var coarseMs = (int)(targetMs - 3.0);
        if (coarseMs > 1)
        {
            token.WaitHandle.WaitOne(coarseMs);
        }

        while (!token.IsCancellationRequested &&
               Stopwatch.GetElapsedTime(start).TotalMilliseconds < targetMs)
        {
            Thread.SpinWait(64);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
    }
}
