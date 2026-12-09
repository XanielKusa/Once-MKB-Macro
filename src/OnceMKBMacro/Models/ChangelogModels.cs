namespace OnceMKBMacro.Models;

/// <summary>
/// A categorized section parsed from GitHub release notes (e.g., Added, Changed, Fixed, Removed).
/// </summary>
public sealed record ChangelogSection(
    string Heading,
    string CategoryKey,
    IReadOnlyList<string> Items);

/// <summary>
/// Represents a single GitHub Release displayed in the in-app Changelog window.
/// </summary>
public sealed record ChangelogRelease(
    string TagName,
    string Name,
    DateTimeOffset? PublishedAt,
    string Body,
    string HtmlUrl,
    bool IsPrerelease,
    bool IsLatest,
    IReadOnlyList<ChangelogSection> Sections)
{
    public string PublishedDateDisplay => PublishedAt.HasValue
        ? PublishedAt.Value.ToLocalTime().ToString("MMM d, yyyy")
        : "Unpublished";

    public bool HasSections => Sections.Count > 0;
}

/// <summary>
/// Result returned by <see cref="Services.IChangelogService.FetchReleasesAsync"/>.
/// </summary>
public sealed record ChangelogFetchResult(
    bool IsSuccess,
    IReadOnlyList<ChangelogRelease> Releases,
    string? ErrorMessage);
