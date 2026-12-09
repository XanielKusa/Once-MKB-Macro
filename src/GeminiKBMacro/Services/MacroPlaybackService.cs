using System.Diagnostics;
using GeminiKBMacro.Interop;
using GeminiKBMacro.Models;

namespace GeminiKBMacro.Services;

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
        _inputSender.ReleaseAllHeldKeys();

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
                        WaitPrecise(ev.DelayFromPreviousMs, token);
                        if (token.IsCancellationRequested)
                        {
                            break;
                        }

                        if (!WaitForFocusIfNeeded(config, token))
                        {
                            break;
                        }
                    }

                    if (ev.InputKind == MacroInputKind.Mouse && ev.MouseButton.HasValue)
                    {
                        if (config.ReplayMousePositions)
                        {
                            _inputSender.MoveCursor(ev.MouseX, ev.MouseY);
                        }

                        if (ev.Action == MacroKeyAction.Down)
                        {
                            _inputSender.SendMouseDown(ev.MouseButton.Value);
                        }
                        else
                        {
                            _inputSender.SendMouseUp(ev.MouseButton.Value);
                        }
                    }
                    else if (ev.Key is not null)
                    {
                        if (ev.Action == MacroKeyAction.Down)
                        {
                            _inputSender.SendKeyDown(ev.Key);
                        }
                        else
                        {
                            _inputSender.SendKeyUp(ev.Key);
                        }
                    }
                }

                // Release any unclosed keys at the end of each iteration.
                _inputSender.ReleaseAllHeldKeys();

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
            _inputSender.ReleaseAllHeldKeys();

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
            _inputSender.ReleaseAllHeldKeys();
            token.WaitHandle.WaitOne(40);
        }

        if (token.IsCancellationRequested)
        {
            return false;
        }

        SetPausedForFocus(false);
        return true;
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
