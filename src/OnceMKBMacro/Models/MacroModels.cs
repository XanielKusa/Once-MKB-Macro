using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace OnceMKBMacro.Models;

public enum MacroInputKind
{
    Keyboard,
    Mouse
}

public enum MacroKeyAction
{
    Down,
    Up,
    Move,
    ScrollVertical,
    ScrollHorizontal
}

public enum MouseRecordMode
{
    ActionsOnly,
    ExactPath
}

public enum MacroCoordinateMode
{
    ScreenAbsolute,
    WindowRelative
}

public enum MacroPlaybackMode
{
    Once,
    RepeatCount,
    LoopUntilStopped
}

/// <summary>
/// A single recorded keyboard or mouse event with its delay from the previous event.
/// </summary>
public sealed record MacroEvent
{
    public MacroInputKind InputKind { get; init; } = MacroInputKind.Keyboard;
    public KeyBinding? Key { get; init; }
    public MouseButtonKind? MouseButton { get; init; }
    public int MouseX { get; init; }
    public int MouseY { get; init; }
    public int ScrollDelta { get; init; }
    public bool IsWindowRelative { get; init; }
    public MacroKeyAction Action { get; init; }
    public long DelayFromPreviousMs { get; init; }

    public MacroEvent()
    {
    }

    public MacroEvent(KeyBinding key, MacroKeyAction action, long delayFromPreviousMs)
    {
        InputKind = MacroInputKind.Keyboard;
        Key = key;
        Action = action;
        DelayFromPreviousMs = delayFromPreviousMs;
    }

    public static MacroEvent CreateMouse(
        MouseButtonKind button,
        MacroKeyAction action,
        int x,
        int y,
        long delayFromPreviousMs,
        bool isWindowRelative = false) => new()
        {
            InputKind = MacroInputKind.Mouse,
            MouseButton = button,
            MouseX = x,
            MouseY = y,
            IsWindowRelative = isWindowRelative,
            Action = action,
            DelayFromPreviousMs = delayFromPreviousMs
        };

    public static MacroEvent CreateMouseMove(
        int x,
        int y,
        long delayFromPreviousMs,
        bool isWindowRelative = false) => new()
        {
            InputKind = MacroInputKind.Mouse,
            MouseX = x,
            MouseY = y,
            IsWindowRelative = isWindowRelative,
            Action = MacroKeyAction.Move,
            DelayFromPreviousMs = delayFromPreviousMs
        };

    public static MacroEvent CreateMouseScroll(
        int scrollDelta,
        bool isHorizontal,
        int x,
        int y,
        long delayFromPreviousMs,
        bool isWindowRelative = false) => new()
        {
            InputKind = MacroInputKind.Mouse,
            MouseX = x,
            MouseY = y,
            ScrollDelta = scrollDelta,
            IsWindowRelative = isWindowRelative,
            Action = isHorizontal ? MacroKeyAction.ScrollHorizontal : MacroKeyAction.ScrollVertical,
            DelayFromPreviousMs = delayFromPreviousMs
        };
}

/// <summary>
/// Options controlling how a macro recording session captures mouse movements and coordinates.
/// </summary>
public sealed record MacroRecordingOptions(
    MouseRecordMode MouseRecordMode = MouseRecordMode.ActionsOnly,
    MacroCoordinateMode CoordinateMode = MacroCoordinateMode.ScreenAbsolute,
    int MoveMinDistancePx = 8,
    int MoveMinIntervalMs = 20,
    int MaxRecordedEvents = 4000,
    Func<(int X, int Y), (int X, int Y, bool IsRelative)>? CoordinateTransformer = null);

/// <summary>
/// A named keyboard/mouse macro containing recorded press, release, move, and scroll events.
/// </summary>
public sealed class MacroDefinition : INotifyPropertyChanged
{
    public const double MinPlaybackSpeed = 0.25;
    public const double MaxPlaybackSpeed = 4.0;

    private string _name = string.Empty;
    private List<MacroEvent> _events = new();
    private MacroPlaybackMode _defaultPlaybackMode = MacroPlaybackMode.Once;
    private int _defaultRepeatCount = 3;
    private double _defaultPlaybackSpeed = 1.0;
    private MacroCoordinateMode _coordinateMode = MacroCoordinateMode.ScreenAbsolute;
    private string? _referenceWindowProcessName;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    public List<MacroEvent> Events
    {
        get => _events;
        set
        {
            if (SetField(ref _events, value))
            {
                OnPropertyChanged(nameof(EventCount));
                OnPropertyChanged(nameof(KeyPressCount));
                OnPropertyChanged(nameof(TotalDurationMs));
                OnPropertyChanged(nameof(HasMousePathOrScroll));
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public MacroPlaybackMode DefaultPlaybackMode
    {
        get => _defaultPlaybackMode;
        set => SetField(ref _defaultPlaybackMode, value);
    }

    public int DefaultRepeatCount
    {
        get => _defaultRepeatCount;
        set => SetField(ref _defaultRepeatCount, value);
    }

    public double DefaultPlaybackSpeed
    {
        get => _defaultPlaybackSpeed;
        set => SetField(ref _defaultPlaybackSpeed, ClampPlaybackSpeed(value));
    }

    public MacroCoordinateMode CoordinateMode
    {
        get => _coordinateMode;
        set => SetField(ref _coordinateMode, value);
    }

    public string? ReferenceWindowProcessName
    {
        get => _referenceWindowProcessName;
        set => SetField(ref _referenceWindowProcessName, value);
    }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public int EventCount => _events.Count;

    [JsonIgnore]
    public int KeyPressCount => _events.Count(e => e.Action == MacroKeyAction.Down);

    [JsonIgnore]
    public long TotalDurationMs => _events.Sum(e => Math.Max(0, e.DelayFromPreviousMs));

    [JsonIgnore]
    public bool HasMousePathOrScroll => _events.Any(e =>
        e.InputKind == MacroInputKind.Mouse &&
        e.Action is MacroKeyAction.Move or MacroKeyAction.ScrollVertical or MacroKeyAction.ScrollHorizontal);

    [JsonIgnore]
    public string Summary
    {
        get
        {
            var presses = KeyPressCount;
            var mouseClicks = _events.Count(e => e.InputKind == MacroInputKind.Mouse && e.Action == MacroKeyAction.Down);
            var scrolls = _events.Count(e => e.InputKind == MacroInputKind.Mouse && e.Action is MacroKeyAction.ScrollVertical or MacroKeyAction.ScrollHorizontal);
            var moves = _events.Count(e => e.InputKind == MacroInputKind.Mouse && e.Action == MacroKeyAction.Move);

            string label;
            if (moves > 0)
            {
                var actionTotal = presses + scrolls;
                if (actionTotal == 0)
                {
                    label = moves == 1 ? "1 move" : $"path ({moves} pts)";
                }
                else
                {
                    label = actionTotal == 1 ? "1 action (path)" : $"{actionTotal} actions (path)";
                }
            }
            else if (scrolls > 0 && presses == 0)
            {
                label = scrolls == 1 ? "1 scroll" : $"{scrolls} scrolls";
            }
            else if (scrolls > 0)
            {
                var total = presses + scrolls;
                label = total == 1 ? "1 action" : $"{total} actions";
            }
            else
            {
                label = mouseClicks > 0 && presses > mouseClicks
                    ? $"{presses} inputs"
                    : mouseClicks > 0
                        ? (mouseClicks == 1 ? "1 click" : $"{mouseClicks} clicks")
                        : (presses == 1 ? "1 press" : $"{presses} presses");
            }

            return $"{label} • {FormatDuration(TotalDurationMs)}";
        }
    }

    public static double ClampPlaybackSpeed(double speed)
    {
        if (double.IsNaN(speed) || double.IsInfinity(speed) || speed <= 0)
        {
            return 1.0;
        }

        return Math.Clamp(Math.Round(speed, 2), MinPlaybackSpeed, MaxPlaybackSpeed);
    }

    public static string FormatDuration(long totalMs)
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
            ? $"{ts.Seconds}.{ts.Milliseconds / 100} s"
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
}

/// <summary>
/// Immutable configuration snapshot passed to <see cref="Services.IMacroPlaybackService"/>.
/// </summary>
public sealed record MacroPlaybackConfig(
    MacroDefinition Macro,
    MacroPlaybackMode Mode,
    int RepeatCount,
    bool OnlyWhenWindowFocused,
    WindowInfo? TargetWindow,
    bool ReplayMousePositions = false,
    double PlaybackSpeed = 1.0);
