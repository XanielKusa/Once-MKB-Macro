namespace OnceMKBMacro.Models;

/// <summary>
/// Represents a visible top-level application window that can be targeted for focus gating.
/// </summary>
public sealed record WindowInfo(
    IntPtr Handle,
    string Title,
    string ProcessName,
    uint ProcessId,
    string? RequiredTitleContains = null)
{
    private const int MaxTitleLength = 52;

    /// <summary>
    /// Formatted label shown in the target window selector dropdown.
    /// </summary>
    public string DisplayLabel
    {
        get
        {
            var truncatedTitle = Title.Length > MaxTitleLength
                ? $"{Title[..(MaxTitleLength - 1)]}…"
                : Title;
            return $"{ProcessName} — {truncatedTitle}";
        }
    }

    public override string ToString() => DisplayLabel;
}
