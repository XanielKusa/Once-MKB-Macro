using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;

namespace GeminiKBMacro.Models;

public enum MacroInputKind
{
    Keyboard,
    Mouse
}

public enum MacroKeyAction
{
    Down,
    Up
}

public enum MacroPlaybackMode
{
    Once,
    RepeatCount,
    LoopUntilStopped
}

/// <summary>
/// A single recorded keyboard or mouse press/release event with its delay from the previous event.
/// </summary>
public sealed record MacroEvent
{
    public MacroInputKind InputKind { get; init; } = MacroInputKind.Keyboard;
    public KeyBinding? Key { get; init; }
    public MouseButtonKind? MouseButton { get; init; }
    public int MouseX { get; init; }
    public int MouseY { get; init; }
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
        long delayFromPreviousMs) => new()
        {
            InputKind = MacroInputKind.Mouse,
            MouseButton = button,
            MouseX = x,
            MouseY = y,
            Action = action,
            DelayFromPreviousMs = delayFromPreviousMs
        };
}

/// <summary>
/// A named keyboard/mouse macro containing recorded press and release events.
/// </summary>
public sealed class MacroDefinition : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private List<MacroEvent> _events = new();
    private MacroPlaybackMode _defaultPlaybackMode = MacroPlaybackMode.Once;
    private int _defaultRepeatCount = 3;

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

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    [JsonIgnore]
    public int EventCount => _events.Count;

    [JsonIgnore]
    public int KeyPressCount => _events.Count(e => e.Action == MacroKeyAction.Down);

    [JsonIgnore]
    public long TotalDurationMs => _events.Sum(e => Math.Max(0, e.DelayFromPreviousMs));

    [JsonIgnore]
    public string Summary
    {
        get
        {
            var presses = KeyPressCount;
            var mouseClicks = _events.Count(e => e.InputKind == MacroInputKind.Mouse && e.Action == MacroKeyAction.Down);
            var label = mouseClicks > 0 && presses > mouseClicks
                ? $"{presses} inputs"
                : mouseClicks > 0
                    ? (mouseClicks == 1 ? "1 click" : $"{mouseClicks} clicks")
                    : (presses == 1 ? "1 press" : $"{presses} presses");

            return $"{label} • {FormatDuration(TotalDurationMs)}";
        }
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
    bool ReplayMousePositions = false);
