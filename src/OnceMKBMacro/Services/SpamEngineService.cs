using System.Diagnostics;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// High-precision background key-spamming engine with focus gating, random offset support,
/// and guaranteed release of all held keys when stopped or disposed.
/// </summary>
public sealed class SpamEngineService : ISpamEngineService
{
    private readonly IInputSenderService _inputSender;
    private readonly IWindowFocusService _windowFocus;
    private readonly object _lifecycleLock = new();
    private readonly object _heldLock = new();

    private volatile SpamConfig? _activeConfig;
    private KeyBinding? _currentlyHeldKey;
    private CancellationTokenSource? _cts;
    private Task? _workerTask;
    private bool _isRunning;
    private bool _isPausedForFocus;
    private long _pressCount;
    private bool _disposed;

    public event Action? StateChanged;
    public event Action<long>? PressCountChanged;

    public bool IsRunning
    {
        get
        {
            lock (_lifecycleLock)
            {
                return _isRunning;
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

    public long PressCount => Interlocked.Read(ref _pressCount);

    public SpamEngineService(IInputSenderService inputSender, IWindowFocusService windowFocus)
    {
        _inputSender = inputSender ?? throw new ArgumentNullException(nameof(inputSender));
        _windowFocus = windowFocus ?? throw new ArgumentNullException(nameof(windowFocus));
    }

    public void Start(SpamConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        lock (_lifecycleLock)
        {
            if (_disposed || _isRunning)
            {
                return;
            }

            _activeConfig = config;
            Interlocked.Exchange(ref _pressCount, 0);
            _isPausedForFocus = false;
            _isRunning = true;

            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _workerTask = Task.Factory.StartNew(
                () => RunLoop(token),
                token,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        PressCountChanged?.Invoke(0);
        StateChanged?.Invoke();
    }

    public void Stop(bool isEmergency = false)
    {
        Task? workerToWait;
        CancellationTokenSource? ctsToDispose;
        bool wasRunning;

        lock (_lifecycleLock)
        {
            wasRunning = _isRunning;
            _isRunning = false;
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
        ReleaseOwnedHeldKey();

        if (isEmergency)
        {
            _inputSender.ReleaseAllHeldKeys();
        }

        if (wasRunning || isEmergency)
        {
            StateChanged?.Invoke();
        }
    }

    public void UpdateConfig(SpamConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _activeConfig = config;
    }

    private void RunLoop(CancellationToken token)
    {
        var rng = new Random();
        var timerPeriodActive = false;
        KeyBinding? heldKey = null;

        try
        {
            timerPeriodActive = NativeMethods.timeBeginPeriod(1) == 0;

            while (!token.IsCancellationRequested)
            {
                var config = _activeConfig;
                if (config is null)
                {
                    break;
                }

                if (config.OnlyWhenWindowFocused && !_windowFocus.IsTargetWindowFocused(config.TargetWindow))
                {
                    SetPausedForFocus(true);
                    ReleaseOwnedHeldKey();
                    heldKey = null;
                    WaitWithCancellation(40, token);
                    continue;
                }

                SetPausedForFocus(false);

                if (config.HoldKey)
                {
                    if (heldKey is null || !heldKey.MatchesPhysicalKey(config.TargetKey))
                    {
                        if (heldKey is not null)
                        {
                            ReleaseOwnedHeldKey();
                            heldKey = null;
                        }

                        PressOwnedKey(config.TargetKey);
                        heldKey = config.TargetKey;

                        var updatedHoldCount = Interlocked.Increment(ref _pressCount);
                        PressCountChanged?.Invoke(updatedHoldCount);
                    }

                    WaitWithCancellation(30, token);
                    continue;
                }

                if (heldKey is not null)
                {
                    ReleaseOwnedHeldKey();
                    heldKey = null;
                }

                var nextIntervalMs = IntervalCalculator.CalculateNextIntervalMs(
                    config.BaseIntervalMs,
                    config.RandomOffsetEnabled,
                    config.RandomOffsetMs,
                    rng);

                var maxHold = Math.Max(5, nextIntervalMs - 5);
                var holdMs = Math.Clamp(nextIntervalMs / 4, 8, Math.Min(25, maxHold));

                var cycleStartTimestamp = Stopwatch.GetTimestamp();

                PressOwnedKey(config.TargetKey);
                WaitPrecise(holdMs, token);
                ReleaseOwnedKey(config.TargetKey);

                if (token.IsCancellationRequested)
                {
                    break;
                }

                var updatedCount = Interlocked.Increment(ref _pressCount);
                PressCountChanged?.Invoke(updatedCount);

                var elapsedMs = Stopwatch.GetElapsedTime(cycleStartTimestamp).TotalMilliseconds;
                var remainingMs = nextIntervalMs - elapsedMs;
                if (remainingMs > 0)
                {
                    WaitPrecise(remainingMs, token);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown.
        }
        finally
        {
            ReleaseOwnedHeldKey();
            if (timerPeriodActive)
            {
                _ = NativeMethods.timeEndPeriod(1);
            }
        }
    }

    private void PressOwnedKey(KeyBinding key)
    {
        lock (_heldLock)
        {
            _currentlyHeldKey = key;
        }

        _inputSender.SendKeyDown(key);
    }

    private void ReleaseOwnedKey(KeyBinding key)
    {
        lock (_heldLock)
        {
            if (_currentlyHeldKey is not null && _currentlyHeldKey.MatchesPhysicalKey(key))
            {
                _currentlyHeldKey = null;
            }
        }

        _inputSender.SendKeyUp(key);
    }

    private void ReleaseOwnedHeldKey()
    {
        KeyBinding? keyToRelease;
        lock (_heldLock)
        {
            keyToRelease = _currentlyHeldKey;
            _currentlyHeldKey = null;
        }

        if (keyToRelease is not null)
        {
            _inputSender.SendKeyUp(keyToRelease);
        }
    }

    private void SetPausedForFocus(bool paused)
    {
        bool changed;
        lock (_lifecycleLock)
        {
            if (!_isRunning)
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

    private static void WaitWithCancellation(int milliseconds, CancellationToken token)
    {
        if (milliseconds <= 0 || token.IsCancellationRequested)
        {
            return;
        }

        token.WaitHandle.WaitOne(milliseconds);
    }

    private static void WaitPrecise(double targetMs, CancellationToken token)
    {
        if (targetMs <= 0 || token.IsCancellationRequested)
        {
            return;
        }

        var start = Stopwatch.GetTimestamp();

        // Sleep in coarse chunks while more than 3 ms remain, waking immediately on cancellation.
        var coarseMs = (int)(targetMs - 3.0);
        if (coarseMs > 1)
        {
            token.WaitHandle.WaitOne(coarseMs);
        }

        // Spin briefly for the final ~2-3 ms to preserve sub-millisecond cadence.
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
