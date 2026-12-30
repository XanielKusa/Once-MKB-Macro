using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.Json.Serialization;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Models;

public enum FavouriteKind
{
    KeyOnly,
    SpamPreset,
    MousePreset,
    Macro
}

/// <summary>
/// Represents a saved favourite item (a single key, full keyboard preset, mouse preset, or macro).
/// </summary>
public sealed class FavouriteItem : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private MacroPlaybackMode? _macroPlaybackMode;
    private int? _macroRepeatCount;
    private double? _macroPlaybackSpeed;
    private string? _macroSummary;
    private KeyBinding? _customTriggerHotkey;
    private string _triggerBadgeText = "F6";
    private bool _isSelected;
    private bool _isRunning;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name
    {
        get => _name;
        set
        {
            if (SetField(ref _name, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public FavouriteKind Kind { get; set; } = FavouriteKind.KeyOnly;

    public KeyBinding? TargetKey { get; set; }
    public int Minutes { get; set; }
    public int Seconds { get; set; }
    public int Milliseconds { get; set; }
    public bool RandomOffsetEnabled { get; set; }
    public int RandomOffsetMs { get; set; }
    public bool HoldKey { get; set; }
    public bool OnlyWhenWindowFocused { get; set; }
    public string? TargetWindowProcessName { get; set; }

    public MouseButtonKind? MouseButton { get; set; }
    public MouseClickType? MouseClickType { get; set; }
    public bool UseFixedMousePosition { get; set; }
    public int FixedMouseX { get; set; }
    public int FixedMouseY { get; set; }

    public string? MacroId { get; set; }

    public MacroPlaybackMode? MacroPlaybackMode
    {
        get => _macroPlaybackMode;
        set
        {
            if (SetField(ref _macroPlaybackMode, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public int? MacroRepeatCount
    {
        get => _macroRepeatCount;
        set
        {
            if (SetField(ref _macroRepeatCount, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public double? MacroPlaybackSpeed
    {
        get => _macroPlaybackSpeed;
        set
        {
            var normalized = value.HasValue ? MacroDefinition.ClampPlaybackSpeed(value.Value) : (double?)null;
            if (SetField(ref _macroPlaybackSpeed, normalized))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public string? MacroSummary
    {
        get => _macroSummary;
        set
        {
            if (SetField(ref _macroSummary, value))
            {
                OnPropertyChanged(nameof(Summary));
            }
        }
    }

    public KeyBinding? CustomTriggerHotkey
    {
        get => _customTriggerHotkey;
        set
        {
            if (SetField(ref _customTriggerHotkey, value))
            {
                OnPropertyChanged(nameof(HasCustomTriggerHotkey));
            }
        }
    }

    [JsonIgnore]
    public bool HasCustomTriggerHotkey => _customTriggerHotkey is not null;

    [JsonIgnore]
    public string TriggerBadgeText
    {
        get => _triggerBadgeText;
        private set => SetField(ref _triggerBadgeText, value);
    }

    [JsonIgnore]
    public bool IsRunning
    {
        get => _isRunning;
        set => SetField(ref _isRunning, value);
    }

    public void RefreshTriggerDisplay(string globalTriggerDisplay)
    {
        TriggerBadgeText = _customTriggerHotkey?.DisplayName ?? globalTriggerDisplay;
        OnPropertyChanged(nameof(HasCustomTriggerHotkey));
    }

    [JsonIgnore]
    public bool IsSelected
    {
        get => _isSelected;
        set => SetField(ref _isSelected, value);
    }

    [JsonIgnore]
    public string KindBadge => Kind switch
    {
        FavouriteKind.KeyOnly => "KEY",
        FavouriteKind.SpamPreset => "KEYBOARD",
        FavouriteKind.MousePreset => "MOUSE",
        FavouriteKind.Macro => "MACRO",
        _ => "ITEM"
    };

    [JsonIgnore]
    public string Summary
    {
        get
        {
            var keyName = TargetKey?.DisplayName ?? "?";

            return Kind switch
            {
                FavouriteKind.KeyOnly => $"Key: {keyName}",
                FavouriteKind.SpamPreset => BuildPresetSummary(keyName),
                FavouriteKind.MousePreset => BuildMousePresetSummary(),
                FavouriteKind.Macro => BuildMacroSummary(),
                _ => keyName
            };
        }
    }

    private string BuildPresetSummary(string keyName)
    {
        var focusText = OnlyWhenWindowFocused && !string.IsNullOrWhiteSpace(TargetWindowProcessName)
            ? $" • {TargetWindowProcessName}"
            : string.Empty;

        if (HoldKey)
        {
            return $"{keyName} • Hold{focusText}";
        }

        var effectiveMs = IntervalCalculator.CalculateEffectiveIntervalMs(Minutes, Seconds, Milliseconds);
        var duration = FormatCompactDuration(effectiveMs);
        var offsetText = RandomOffsetEnabled && RandomOffsetMs > 0
            ? $" ±{RandomOffsetMs} ms"
            : string.Empty;

        return $"{keyName} • {duration}{offsetText}{focusText}";
    }

    private string BuildMousePresetSummary()
    {
        var buttonName = MouseButtonLabels.GetDisplayName(MouseButton ?? MouseButtonKind.Left);
        var posText = UseFixedMousePosition ? $" @ ({FixedMouseX}, {FixedMouseY})" : string.Empty;

        if (MouseClickType == Models.MouseClickType.Hold)
        {
            return $"{buttonName} (Hold){posText}";
        }

        var clickSuffix = MouseClickType == Models.MouseClickType.Double ? " (Double)" : string.Empty;
        var effectiveMs = IntervalCalculator.CalculateEffectiveIntervalMs(Minutes, Seconds, Milliseconds);
        var duration = FormatCompactDuration(effectiveMs);
        var offsetText = RandomOffsetEnabled && RandomOffsetMs > 0
            ? $" ±{RandomOffsetMs} ms"
            : string.Empty;

        return $"{buttonName}{clickSuffix} • {duration}{offsetText}{posText}";
    }

    private string BuildMacroSummary()
    {
        var modeText = MacroPlaybackMode switch
        {
            Models.MacroPlaybackMode.RepeatCount => $"Repeat {Math.Max(1, MacroRepeatCount ?? 1)}x",
            Models.MacroPlaybackMode.LoopUntilStopped => "Loop until stopped",
            _ => "Play once"
        };

        var speedPart = MacroPlaybackSpeed.HasValue && Math.Abs(MacroPlaybackSpeed.Value - 1.0) > 0.001
            ? $" • {MacroPlaybackSpeed.Value:0.##}x"
            : string.Empty;

        return string.IsNullOrWhiteSpace(MacroSummary)
            ? $"{modeText}{speedPart}"
            : $"{modeText}{speedPart} • {MacroSummary}";
    }

    private static string FormatCompactDuration(int totalMs)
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
            ? $"{ts.Seconds}.{ts.Milliseconds:D3} s"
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
