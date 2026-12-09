using System.Diagnostics;
using GeminiKBMacro.Models;

namespace GeminiKBMacro.Services;

/// <summary>
/// Records physical keyboard and mouse presses/releases with accurate inter-event timing,
/// suppressing OS auto-repeats and auto-closing any held inputs when recording stops.
/// </summary>
public sealed class MacroRecorderService : IMacroRecorderService
{
    private readonly object _sync = new();
    private readonly List<MacroEvent> _events = new();
    private readonly Dictionary<(ushort ScanCode, bool IsExtended, ushort FallbackVk), KeyBinding> _currentlyDownKeys = new();
    private readonly HashSet<MouseButtonKind> _currentlyDownMouseButtons = new();

    private bool _isRecording;
    private long _lastTimestampTicks;
    private long _totalDurationMs;
    private int _pressCount;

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

    public void StartRecording()
    {
        lock (_sync)
        {
            _events.Clear();
            _currentlyDownKeys.Clear();
            _currentlyDownMouseButtons.Clear();
            _lastTimestampTicks = 0;
            _totalDurationMs = 0;
            _pressCount = 0;
            _isRecording = true;
        }

        StateChanged?.Invoke();
        ProgressChanged?.Invoke(0, 0);
    }

    public void RecordPhysicalKey(KeyBinding key, bool isKeyDown, long timestampTicks)
    {
        ArgumentNullException.ThrowIfNull(key);

        int pressCountSnapshot;
        long totalDurationSnapshot;

        lock (_sync)
        {
            if (!_isRecording)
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
            if (!_isRecording)
            {
                return;
            }

            if (isDown)
            {
                if (!_currentlyDownMouseButtons.Add(button))
                {
                    return;
                }

                var delayMs = ComputeDelayLocked(timestampTicks);
                _events.Add(MacroEvent.CreateMouse(button, MacroKeyAction.Down, x, y, delayMs));
                _lastTimestampTicks = timestampTicks;
                _totalDurationMs += delayMs;
                _pressCount++;
            }
            else
            {
                if (!_currentlyDownMouseButtons.Remove(button))
                {
                    return;
                }

                var delayMs = ComputeDelayLocked(timestampTicks);
                _events.Add(MacroEvent.CreateMouse(button, MacroKeyAction.Up, x, y, delayMs));
                _lastTimestampTicks = timestampTicks;
                _totalDurationMs += delayMs;
            }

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
            if (_isRecording && (_currentlyDownKeys.Count > 0 || _currentlyDownMouseButtons.Count > 0))
            {
                var nowTicks = Stopwatch.GetTimestamp();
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

                    _events.Add(MacroEvent.CreateMouse(heldButton, MacroKeyAction.Up, 0, 0, delayMs));
                    _totalDurationMs += delayMs;
                    isFirst = false;
                }
            }

            _currentlyDownKeys.Clear();
            _currentlyDownMouseButtons.Clear();
            _isRecording = false;
            snapshot = new List<MacroEvent>(_events);
        }

        StateChanged?.Invoke();
        return snapshot;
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
