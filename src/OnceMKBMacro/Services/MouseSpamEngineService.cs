using System.Diagnostics;
using OnceMKBMacro.Interop;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Dedicated background mouse auto-clicker engine supporting single/double clicks,
/// optional fixed screen coordinates, random interval offset, and window-focus gating.
/// </summary>
public sealed class MouseSpamEngineService : IMouseSpamEngineService
{
    private readonly IInputSenderService _inputSender;
    private readonly IWindowFocusService _windowFocus;
    private readonly object _lifecycleLock = new();
    private readonly object _heldLock = new();

    private volatile MouseSpamConfig? _activeConfig;
    private MouseButtonKind? _currentlyHeldButton;
    private CancellationTokenSource? _cts;
    private Task? _workerTask;
    private bool _isRunning;
    private bool _isPausedForFocus;
    private long _clickCount;
    private bool _disposed;

    public event Action? StateChanged;
    public event Action<long>? ClickCountChanged;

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

    public long ClickCount => Interlocked.Read(ref _clickCount);

    public MouseSpamEngineService(IInputSenderService inputSender, IWindowFocusService windowFocus)
    {
        _inputSender = inputSender ?? throw new ArgumentNullException(nameof(inputSender));
        _windowFocus = windowFocus ?? throw new ArgumentNullException(nameof(windowFocus));
    }

    public void Start(MouseSpamConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        lock (_lifecycleLock)
        {
            if (_disposed || _isRunning)
            {
                return;
            }

            _activeConfig = config;
            Interlocked.Exchange(ref _clickCount, 0);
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

        ClickCountChanged?.Invoke(0);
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
        ReleaseOwnedHeldButton();

        if (isEmergency)
        {
            _inputSender.ReleaseAllHeldKeys();
        }

        if (wasRunning || isEmergency)
        {
            StateChanged?.Invoke();
        }
    }

    public void UpdateConfig(MouseSpamConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _activeConfig = config;
    }

    private void RunLoop(CancellationToken token)
    {
        var rng = new Random();
        var timerPeriodActive = false;
        MouseButtonKind? heldButton = null;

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
                    ReleaseOwnedHeldButton();
                    heldButton = null;
                    WaitWithCancellation(40, token);
                    continue;
                }

                SetPausedForFocus(false);

                if (config.ClickType == MouseClickType.Hold)
                {
                    if (heldButton != config.Button)
                    {
                        if (heldButton.HasValue)
                        {
                            ReleaseOwnedHeldButton();
                            heldButton = null;
                        }

                        if (config.UseFixedPosition)
                        {
                            _inputSender.MoveCursor(config.FixedX, config.FixedY);
                        }

                        PressOwnedButton(config.Button);
                        heldButton = config.Button;

                        var updatedHoldCount = Interlocked.Increment(ref _clickCount);
                        ClickCountChanged?.Invoke(updatedHoldCount);
                    }

                    WaitWithCancellation(30, token);
                    continue;
                }

                if (heldButton.HasValue)
                {
                    ReleaseOwnedHeldButton();
                    heldButton = null;
                }

                var nextIntervalMs = IntervalCalculator.CalculateNextIntervalMs(
                    config.BaseIntervalMs,
                    config.RandomOffsetEnabled,
                    config.RandomOffsetMs,
                    rng);

                var cycleStartTimestamp = Stopwatch.GetTimestamp();

                if (config.UseFixedPosition)
                {
                    _inputSender.MoveCursor(config.FixedX, config.FixedY);
                }

                if (config.ClickType == MouseClickType.Double)
                {
                    var holdMs = Math.Clamp(nextIntervalMs / 8, 5, 12);
                    var gapMs = Math.Clamp(nextIntervalMs / 4, 8, 25);

                    PressOwnedButton(config.Button);
                    WaitPrecise(holdMs, token);
                    ReleaseOwnedButton(config.Button);

                    if (!token.IsCancellationRequested)
                    {
                        WaitPrecise(gapMs, token);
                    }

                    if (!token.IsCancellationRequested)
                    {
                        PressOwnedButton(config.Button);
                        WaitPrecise(holdMs, token);
                        ReleaseOwnedButton(config.Button);
                    }
                }
                else
                {
                    var maxHold = Math.Max(5, nextIntervalMs - 5);
                    var holdMs = Math.Clamp(nextIntervalMs / 4, 8, Math.Min(25, maxHold));

                    PressOwnedButton(config.Button);
                    WaitPrecise(holdMs, token);
                    ReleaseOwnedButton(config.Button);
                }

                if (token.IsCancellationRequested)
                {
                    break;
                }

                var updatedCount = Interlocked.Increment(ref _clickCount);
                ClickCountChanged?.Invoke(updatedCount);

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
            ReleaseOwnedHeldButton();
            if (timerPeriodActive)
            {
                _ = NativeMethods.timeEndPeriod(1);
            }
        }
    }

    private void PressOwnedButton(MouseButtonKind button)
    {
        lock (_heldLock)
        {
            _currentlyHeldButton = button;
        }

        _inputSender.SendMouseDown(button);
    }

    private void ReleaseOwnedButton(MouseButtonKind button)
    {
        lock (_heldLock)
        {
            if (_currentlyHeldButton == button)
            {
                _currentlyHeldButton = null;
            }
        }

        _inputSender.SendMouseUp(button);
    }

    private void ReleaseOwnedHeldButton()
    {
        MouseButtonKind? buttonToRelease;
        lock (_heldLock)
        {
            buttonToRelease = _currentlyHeldButton;
            _currentlyHeldButton = null;
        }

        if (buttonToRelease.HasValue)
        {
            _inputSender.SendMouseUp(buttonToRelease.Value);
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
