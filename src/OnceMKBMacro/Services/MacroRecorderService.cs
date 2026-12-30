using System.Diagnostics;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Records physical keyboard and mouse actions (clicks, drags, cursor paths, and scrolls)
/// with accurate inter-event timing, pause/resume support, and auto-closing of held inputs.
/// </summary>
public sealed class MacroRecorderService : IMacroRecorderService
{
    private const double MoveProgressNotifyIntervalMs = 80.0;

    private readonly object _sync = new();
    private readonly List<MacroEvent> _events = new();
    private readonly Dictionary<(ushort ScanCode, bool IsExtended, ushort FallbackVk), KeyBinding> _currentlyDownKeys = new();
    private readonly HashSet<MouseButtonKind> _currentlyDownMouseButtons = new();
    private readonly Dictionary<MouseButtonKind, (int X, int Y, bool IsRelative)> _currentlyDownMousePositions = new();

    private MacroRecordingOptions _options = new();
    private bool _isRecording;
    private bool _isPaused;
    private long _pausedAtTicks;
    private long _lastTimestampTicks;
    private long _totalDurationMs;
    private int _pressCount;

    private bool _hasLastMoveSample;
    private int _lastSampledX;
    private int _lastSampledY;
    private long _lastMoveSampleTicks;
    private long _lastProgressNotifyTicks;

    public event Action? StateChanged;
    public event Action<int, long>? ProgressChanged;

    public bool IsRecording
    {
        get
        {
            lock (_sync)
            {
                return _isRecording;
            }
        }
    }

    public bool IsPaused
    {
        get
        {
            lock (_sync)
            {
                return _isPaused;
            }
        }
    }

    public int RecordedEventCount
    {
        get
        {
            lock (_sync)
            {
                return _events.Count;
            }
        }
    }

    public void StartRecording() => StartRecording(new MacroRecordingOptions());

    public void StartRecording(MacroRecordingOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        lock (_sync)
        {
            _options = options;
            _events.Clear();
            _currentlyDownKeys.Clear();
            _currentlyDownMouseButtons.Clear();
            _currentlyDownMousePositions.Clear();
            _lastTimestampTicks = 0;
            _pausedAtTicks = 0;
            _totalDurationMs = 0;
            _pressCount = 0;
            _hasLastMoveSample = false;
            _lastSampledX = 0;
            _lastSampledY = 0;
            _lastMoveSampleTicks = 0;
            _lastProgressNotifyTicks = 0;
            _isPaused = false;
            _isRecording = true;
        }

        StateChanged?.Invoke();
        ProgressChanged?.Invoke(0, 0);
    }

    public void PauseRecording()
    {
        var changed = false;

        lock (_sync)
        {
            if (!_isRecording || _isPaused)
            {
                return;
            }

            var nowTicks = Stopwatch.GetTimestamp();
            CloseHeldInputsLocked(nowTicks);
            _isPaused = true;
            _pausedAtTicks = nowTicks;
            _hasLastMoveSample = false;
            changed = true;
        }

        if (changed)
        {
            StateChanged?.Invoke();
        }
    }

    public void ResumeRecording()
    {
        var changed = false;

        lock (_sync)
        {
            if (!_isRecording || !_isPaused)
            {
                return;
            }

            var nowTicks = Stopwatch.GetTimestamp();
            if (_events.Count > 0 && _pausedAtTicks > 0 && nowTicks > _pausedAtTicks)
            {
                _lastTimestampTicks += nowTicks - _pausedAtTicks;
            }

            _pausedAtTicks = 0;
            _hasLastMoveSample = false;
            _isPaused = false;
            changed = true;
        }

        if (changed)
        {
            StateChanged?.Invoke();
        }
    }

    public void RecordPhysicalKey(KeyBinding key, bool isKeyDown, long timestampTicks)
    {
        ArgumentNullException.ThrowIfNull(key);

        int pressCountSnapshot;
        long totalDurationSnapshot;

        lock (_sync)
        {
            if (!_isRecording || _isPaused)
            {
                return;
            }

            var keyId = GetPhysicalKeyId(key);

            if (isKeyDown)
            {
                if (_currentlyDownKeys.ContainsKey(keyId))
                {
                    return;
                }

                var delayMs = ComputeDelayLocked(timestampTicks);
                _events.Add(new MacroEvent(key, MacroKeyAction.Down, delayMs));
                _currentlyDownKeys[keyId] = key;
                _lastTimestampTicks = timestampTicks;
                _totalDurationMs += delayMs;
                _pressCount++;
            }
            else
            {
                if (!_currentlyDownKeys.Remove(keyId))
                {
                    return;
                }

                var delayMs = ComputeDelayLocked(timestampTicks);
                _events.Add(new MacroEvent(key, MacroKeyAction.Up, delayMs));
                _lastTimestampTicks = timestampTicks;
                _totalDurationMs += delayMs;
            }

            pressCountSnapshot = _pressCount;
            totalDurationSnapshot = _totalDurationMs;
        }

        ProgressChanged?.Invoke(pressCountSnapshot, totalDurationSnapshot);
    }

    public void RecordPhysicalMouse(MouseButtonKind button, bool isDown, int x, int y, long timestampTicks)
    {
        int pressCountSnapshot;
        long totalDurationSnapshot;

        lock (_sync)
        {
            if (!_isRecording || _isPaused)
            {
                return;
            }

            var (tx, ty, isRel) = TransformCoordinateLocked(x, y);

            if (isDown)
            {
                if (!_currentlyDownMouseButtons.Add(button))
                {
                    return;
                }

                var delayMs = ComputeDelayLocked(timestampTicks);
                _events.Add(MacroEvent.CreateMouse(button, MacroKeyAction.Down, tx, ty, delayMs, isRel));
                _currentlyDownMousePositions[button] = (tx, ty, isRel);
                _lastTimestampTicks = timestampTicks;
                _totalDurationMs += delayMs;
                _pressCount++;
                _hasLastMoveSample = true;
                _lastSampledX = tx;
                _lastSampledY = ty;
                _lastMoveSampleTicks = timestampTicks;
            }
            else
            {
                if (!_currentlyDownMouseButtons.Remove(button))
                {
                    return;
                }

                _currentlyDownMousePositions.Remove(button);
                var delayMs = ComputeDelayLocked(timestampTicks);
                _events.Add(MacroEvent.CreateMouse(button, MacroKeyAction.Up, tx, ty, delayMs, isRel));
                _lastTimestampTicks = timestampTicks;
                _totalDurationMs += delayMs;
                _hasLastMoveSample = true;
                _lastSampledX = tx;
                _lastSampledY = ty;
                _lastMoveSampleTicks = timestampTicks;
            }

            pressCountSnapshot = _pressCount;
            totalDurationSnapshot = _totalDurationMs;
        }

        ProgressChanged?.Invoke(pressCountSnapshot, totalDurationSnapshot);
    }

    public void RecordPhysicalMouseMove(int x, int y, long timestampTicks)
    {
        bool shouldNotify = false;
        int pressCountSnapshot = 0;
        long totalDurationSnapshot = 0;

        lock (_sync)
        {
            if (!_isRecording || _isPaused)
            {
                return;
            }

            if (_options.MouseRecordMode != MouseRecordMode.ExactPath)
            {
                return;
            }

            if (_events.Count >= Math.Max(1, _options.MaxRecordedEvents))
            {
                return;
            }

            var (tx, ty, isRel) = TransformCoordinateLocked(x, y);

            if (_hasLastMoveSample)
            {
                var dx = (long)tx - _lastSampledX;
                var dy = (long)ty - _lastSampledY;
                var distSq = (dx * dx) + (dy * dy);
                var minDist = Math.Max(1, _options.MoveMinDistancePx);
                var minDistSq = (long)minDist * minDist;
                var largeDistSq = minDistSq * 9;
                var elapsedMs = Stopwatch.GetElapsedTime(_lastMoveSampleTicks, timestampTicks).TotalMilliseconds;

                if (distSq < largeDistSq && (distSq < minDistSq || elapsedMs < Math.Max(0, _options.MoveMinIntervalMs)))
                {
                    return;
                }
            }

            var delayMs = ComputeDelayLocked(timestampTicks);
            _events.Add(MacroEvent.CreateMouseMove(tx, ty, delayMs, isRel));
            _lastTimestampTicks = timestampTicks;
            _totalDurationMs += delayMs;

            foreach (var held in _currentlyDownMouseButtons)
            {
                _currentlyDownMousePositions[held] = (tx, ty, isRel);
            }

            _hasLastMoveSample = true;
            _lastSampledX = tx;
            _lastSampledY = ty;
            _lastMoveSampleTicks = timestampTicks;

            if (_lastProgressNotifyTicks == 0 ||
                Stopwatch.GetElapsedTime(_lastProgressNotifyTicks, timestampTicks).TotalMilliseconds >= MoveProgressNotifyIntervalMs)
            {
                _lastProgressNotifyTicks = timestampTicks;
                pressCountSnapshot = _pressCount;
                totalDurationSnapshot = _totalDurationMs;
                shouldNotify = true;
            }
        }

        if (shouldNotify)
        {
            ProgressChanged?.Invoke(pressCountSnapshot, totalDurationSnapshot);
        }
    }

    public void RecordPhysicalMouseWheel(int delta, bool isHorizontal, int x, int y, long timestampTicks)
    {
        if (delta == 0)
        {
            return;
        }

        int pressCountSnapshot;
        long totalDurationSnapshot;

        lock (_sync)
        {
            if (!_isRecording || _isPaused)
            {
                return;
            }

            if (_events.Count >= Math.Max(1, _options.MaxRecordedEvents))
            {
                return;
            }

            var (tx, ty, isRel) = TransformCoordinateLocked(x, y);
            var delayMs = ComputeDelayLocked(timestampTicks);
            _events.Add(MacroEvent.CreateMouseScroll(delta, isHorizontal, tx, ty, delayMs, isRel));
            _lastTimestampTicks = timestampTicks;
            _totalDurationMs += delayMs;
            _pressCount++;

            pressCountSnapshot = _pressCount;
            totalDurationSnapshot = _totalDurationMs;
        }

        ProgressChanged?.Invoke(pressCountSnapshot, totalDurationSnapshot);
    }

    public IReadOnlyList<MacroEvent> StopRecording()
    {
        List<MacroEvent> snapshot;

        lock (_sync)
        {
            if (_isRecording && !_isPaused)
            {
                CloseHeldInputsLocked(Stopwatch.GetTimestamp());
            }

            _currentlyDownKeys.Clear();
            _currentlyDownMouseButtons.Clear();
            _currentlyDownMousePositions.Clear();
            _isRecording = false;
            _isPaused = false;
            _hasLastMoveSample = false;
            snapshot = new List<MacroEvent>(_events);
        }

        StateChanged?.Invoke();
        return snapshot;
    }

    private void CloseHeldInputsLocked(long nowTicks)
    {
        if (_currentlyDownKeys.Count == 0 && _currentlyDownMouseButtons.Count == 0)
        {
            return;
        }

        var isFirst = true;

        foreach (var heldKey in _currentlyDownKeys.Values)
        {
            var delayMs = isFirst && _events.Count > 0
                ? (long)Math.Max(0, Stopwatch.GetElapsedTime(_lastTimestampTicks, nowTicks).TotalMilliseconds)
                : 0L;

            _events.Add(new MacroEvent(heldKey, MacroKeyAction.Up, delayMs));
            _totalDurationMs += delayMs;
            isFirst = false;
        }

        foreach (var heldButton in _currentlyDownMouseButtons)
        {
            var delayMs = isFirst && _events.Count > 0
                ? (long)Math.Max(0, Stopwatch.GetElapsedTime(_lastTimestampTicks, nowTicks).TotalMilliseconds)
                : 0L;

            var pos = _currentlyDownMousePositions.TryGetValue(heldButton, out var saved)
                ? saved
                : (X: 0, Y: 0, IsRelative: false);

            _events.Add(MacroEvent.CreateMouse(heldButton, MacroKeyAction.Up, pos.X, pos.Y, delayMs, pos.IsRelative));
            _totalDurationMs += delayMs;
            isFirst = false;
        }

        _currentlyDownKeys.Clear();
        _currentlyDownMouseButtons.Clear();
        _currentlyDownMousePositions.Clear();
        _lastTimestampTicks = nowTicks;
    }

    private (int X, int Y, bool IsRelative) TransformCoordinateLocked(int x, int y)
    {
        var transformer = _options.CoordinateTransformer;
        return transformer is not null ? transformer((x, y)) : (x, y, false);
    }

    private long ComputeDelayLocked(long timestampTicks)
    {
        return _events.Count == 0
            ? 0L
            : (long)Math.Max(0, Stopwatch.GetElapsedTime(_lastTimestampTicks, timestampTicks).TotalMilliseconds);
    }

    private static (ushort ScanCode, bool IsExtended, ushort FallbackVk) GetPhysicalKeyId(KeyBinding key)
    {
        return key.ScanCode != 0
            ? (key.ScanCode, key.IsExtended, (ushort)0)
            : ((ushort)0, key.IsExtended, key.VirtualKey);
    }
}
