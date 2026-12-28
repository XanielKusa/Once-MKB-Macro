namespace OnceMKBMacro.Models;

public enum MouseButtonKind
{
    Left,
    Right,
    Middle,
    XButton1,
    XButton2
}

public enum MouseClickType
{
    Single,
    Double,
    Hold
}

public sealed record MouseButtonOption(MouseButtonKind Button, string DisplayName)
{
    public override string ToString() => DisplayName;
}

public static class MouseButtonLabels
{
    public static IReadOnlyList<MouseButtonOption> All { get; } =
    [
        new MouseButtonOption(MouseButtonKind.Left, "Left Click"),
        new MouseButtonOption(MouseButtonKind.Right, "Right Click"),
        new MouseButtonOption(MouseButtonKind.Middle, "Middle Click"),
        new MouseButtonOption(MouseButtonKind.XButton1, "Side 1 (Back)"),
        new MouseButtonOption(MouseButtonKind.XButton2, "Side 2 (Forward)")
    ];

    public static string GetDisplayName(MouseButtonKind button) => button switch
    {
        MouseButtonKind.Left => "Left Click",
        MouseButtonKind.Right => "Right Click",
        MouseButtonKind.Middle => "Middle Click",
        MouseButtonKind.XButton1 => "Side 1 (Back)",
        MouseButtonKind.XButton2 => "Side 2 (Forward)",
        _ => button.ToString()
    };
}

/// <summary>
/// Immutable configuration snapshot used by the dedicated mouse auto-clicker engine.
/// </summary>
public sealed record MouseSpamConfig(
    MouseButtonKind Button,
    MouseClickType ClickType,
    bool UseFixedPosition,
    int FixedX,
    int FixedY,
    int BaseIntervalMs,
    bool RandomOffsetEnabled,
    int RandomOffsetMs,
    bool OnlyWhenWindowFocused,
    WindowInfo? TargetWindow);
