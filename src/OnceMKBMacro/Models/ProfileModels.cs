using System.Text.Json.Serialization;
using System.Windows.Media;

namespace OnceMKBMacro.Models;

public enum AppSection
{
    General,
    FocusedApps
}

public enum ProfileIconSourceKind
{
    None,
    NativeApp,
    OnlineCached,
    CustomLocal,
    EmbeddedShare
}

/// <summary>
/// Icon metadata for a game or application profile, referencing only a relative filename
/// inside the local %AppData%\Once MKB Macro\icons cache directory.
/// </summary>
public sealed class ProfileIconInfo
{
    public ProfileIconSourceKind SourceKind { get; set; } = ProfileIconSourceKind.None;
    public string? CachedIconFileName { get; set; }
    public string? OriginalSourceUrl { get; set; }

    public ProfileIconInfo Clone() => new()
    {
        SourceKind = SourceKind,
        CachedIconFileName = CachedIconFileName,
        OriginalSourceUrl = OriginalSourceUrl
    };
}

/// <summary>
/// Represents an installed/running host application or platform (e.g., Firefox, GeForce NOW, or a native game executable).
/// </summary>
public sealed class PlatformDefinition
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ProcessName { get; set; } = string.Empty;
    public string ExecutableName { get; set; } = string.Empty;
    public string? ExecutablePath { get; set; }
    public string DisplayName { get; set; } = string.Empty;
    public bool IsMultiGamePlatform { get; set; }
    public string? CachedIconFileName { get; set; }

    public override string ToString() => DisplayName;
}

/// <summary>
/// Reusable game or application configuration independent of any specific launcher or browser platform.
/// </summary>
public sealed class GameProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = string.Empty;
    public ProfileIconInfo Icon { get; set; } = new();
    public PresetConfiguration Configuration { get; set; } = PresetConfiguration.CreateDefault();
    public string? Notes { get; set; }
    public string? SourceAttribution { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Session-only imported profiles can be used immediately without being written to disk.
    /// </summary>
    [JsonIgnore]
    public bool IsSessionOnly { get; set; }
}

/// <summary>
/// Associates a reusable <see cref="GameProfile"/> with a specific <see cref="PlatformDefinition"/>
/// and optional window-title matching rule and platform icon overlay preference.
/// </summary>
public sealed class ProfilePlatformAssociation
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ProfileId { get; set; } = string.Empty;
    public string PlatformId { get; set; } = string.Empty;
    public string? WindowTitleContains { get; set; }
    public bool UsePlatformOverlay { get; set; }
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastUsedUtc { get; set; } = DateTime.UtcNow;
}

/// <summary>
/// Live snapshot of the currently detected external foreground application.
/// </summary>
public sealed record DetectedAppInfo(
    IntPtr WindowHandle,
    uint ProcessId,
    string ProcessName,
    string ExecutableName,
    string? ExecutablePath,
    string DisplayName,
    string WindowTitle,
    bool IsMultiGamePlatform,
    bool IsWindowOpen = true)
{
    public string DropdownLabel => string.IsNullOrWhiteSpace(WindowTitle)
        ? DisplayName
        : $"{DisplayName} — {(WindowTitle.Length > 48 ? WindowTitle[..47] + "…" : WindowTitle)}";

    public override string ToString() => DropdownLabel;
}

public enum ProfileMatchStatus
{
    NoProfilesForApp,
    UniqueMatch,
    TitleRuleMatch,
    AmbiguousMultipleProfiles,
    MultiGameRequiresSelection
}

public sealed record ProfileMatchResult(
    ProfileMatchStatus Status,
    PlatformDefinition? Platform,
    IReadOnlyList<ProfilePlatformAssociation> MatchingAssociations,
    string? RecommendedProfileId,
    string StatusMessage);

/// <summary>
/// UI projection pairing a <see cref="GameProfile"/> with its active platform association and composed icon.
/// </summary>
public sealed class ProfileDisplayItem
{
    public GameProfile Profile { get; init; } = new();
    public ProfilePlatformAssociation? Association { get; init; }
    public PlatformDefinition? Platform { get; init; }
    public string DisplayName { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string PlatformBadge { get; init; } = string.Empty;
    public string TitleRuleSummary { get; init; } = string.Empty;
    public bool IsSessionOnly { get; init; }
    public int LinkedPlatformCount { get; init; }
    public bool IsSharedAcrossPlatforms => LinkedPlatformCount > 1;
    public ImageSource? CompositeIcon { get; init; }

    public bool HasPlatformBadge => !string.IsNullOrWhiteSpace(PlatformBadge);
    public bool HasTitleRule => !string.IsNullOrWhiteSpace(TitleRuleSummary);

    public override string ToString() => DisplayName;
}

/// <summary>
/// Summary row for viewing and removing any saved Focused App profile in the profile manager dialog.
/// </summary>
public sealed class SavedProfileOverviewItem
{
    public string ProfileId { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public ImageSource? Icon { get; init; }
    public string LinkedPlatformsSummary { get; init; } = string.Empty;
    public string ConfigSummary { get; init; } = string.Empty;
    public bool IsSessionOnly { get; init; }
    public bool IsSharedAcrossPlatforms { get; init; }
    public bool IsActive { get; init; }
}
