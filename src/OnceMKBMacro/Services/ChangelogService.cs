using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Fetches public GitHub Releases without requiring user authentication and parses
/// release metadata and categorized markdown notes for the in-app Changelog window.
/// </summary>
public sealed class ChangelogService : IChangelogService
{
    public const string DefaultReleasesApiUrl = "https://api.github.com/repos/XanielKusa/Once-MKB-Macro/releases?per_page=30";
    public const string DefaultReleasesWebUrl = "https://github.com/XanielKusa/Once-MKB-Macro/releases";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly HttpClient SharedHttpClient = CreateDefaultHttpClient();

    private readonly HttpClient _httpClient;
    private readonly string _releasesApiUrl;

    public string ReleasesWebUrl { get; }

    public ChangelogService(
        HttpClient? httpClient = null,
        string? releasesApiUrl = null,
        string? releasesWebUrl = null)
    {
        _httpClient = httpClient ?? SharedHttpClient;
        _releasesApiUrl = string.IsNullOrWhiteSpace(releasesApiUrl) ? DefaultReleasesApiUrl : releasesApiUrl;
        ReleasesWebUrl = string.IsNullOrWhiteSpace(releasesWebUrl) ? DefaultReleasesWebUrl : releasesWebUrl;
    }

    public async Task<ChangelogFetchResult> FetchReleasesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, _releasesApiUrl);
            request.Headers.UserAgent.ParseAdd("OnceMKBMacro/1.0");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
            request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var errorMessage = response.StatusCode switch
                {
                    HttpStatusCode.Forbidden or (HttpStatusCode)429 =>
                        "GitHub API rate limit reached. Please wait a moment and click Retry, or open Releases on GitHub.",
                    HttpStatusCode.NotFound =>
                        "Release history could not be found on GitHub.",
                    _ =>
                        $"Unable to load changelog from GitHub (HTTP {(int)response.StatusCode})."
                };

                return new ChangelogFetchResult(false, Array.Empty<ChangelogRelease>(), errorMessage);
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var releases = ParseReleasesJson(json);
            return new ChangelogFetchResult(true, releases, null);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new ChangelogFetchResult(
                false,
                Array.Empty<ChangelogRelease>(),
                "Request to GitHub timed out. Check your internet connection and try again.");
        }
        catch (HttpRequestException)
        {
            return new ChangelogFetchResult(
                false,
                Array.Empty<ChangelogRelease>(),
                "Could not connect to GitHub. Check your internet connection and try again.");
        }
        catch (JsonException)
        {
            return new ChangelogFetchResult(
                false,
                Array.Empty<ChangelogRelease>(),
                "Received unexpected release data from GitHub. Please try again later.");
        }
    }

    public static IReadOnlyList<ChangelogRelease> ParseReleasesJson(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<ChangelogRelease>();
        }

        var dtos = JsonSerializer.Deserialize<List<GitHubReleaseDto>>(json, JsonOptions);
        if (dtos is null || dtos.Count == 0)
        {
            return Array.Empty<ChangelogRelease>();
        }

        var ordered = dtos
            .Where(d => !d.Draft)
            .OrderByDescending(d => d.PublishedAt ?? d.CreatedAt ?? DateTimeOffset.MinValue)
            .ToList();

        var results = new List<ChangelogRelease>(ordered.Count);
        for (var i = 0; i < ordered.Count; i++)
        {
            var dto = ordered[i];
            var tag = string.IsNullOrWhiteSpace(dto.TagName) ? "v0.0" : dto.TagName.Trim();
            var title = string.IsNullOrWhiteSpace(dto.Name) ? tag : dto.Name.Trim();
            var body = dto.Body?.Trim() ?? string.Empty;
            var htmlUrl = string.IsNullOrWhiteSpace(dto.HtmlUrl) ? DefaultReleasesWebUrl : dto.HtmlUrl.Trim();
            var sections = ParseMarkdownSections(body);

            results.Add(new ChangelogRelease(
                tag,
                title,
                dto.PublishedAt ?? dto.CreatedAt,
                body,
                htmlUrl,
                dto.Prerelease,
                IsLatest: i == 0,
                sections));
        }

        return results;
    }

    public static IReadOnlyList<ChangelogSection> ParseMarkdownSections(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return Array.Empty<ChangelogSection>();
        }

        var sections = new List<ChangelogSection>();
        var currentHeading = "Overview";
        var currentCategory = "General";
        var currentItems = new List<string>();

        void FlushSection()
        {
            if (currentItems.Count > 0)
            {
                sections.Add(new ChangelogSection(
                    currentHeading,
                    currentCategory,
                    currentItems.ToList()));
                currentItems.Clear();
            }
        }

        var lines = markdown.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }

            if (line.StartsWith('#'))
            {
                FlushSection();
                var heading = StripMarkdownEmphasis(line.TrimStart('#').Trim());
                if (!string.IsNullOrWhiteSpace(heading))
                {
                    currentHeading = heading;
                    currentCategory = NormalizeCategoryKey(heading);
                }
                continue;
            }

            if (line.StartsWith("- ", StringComparison.Ordinal) ||
                line.StartsWith("* ", StringComparison.Ordinal) ||
                line.StartsWith("• ", StringComparison.Ordinal))
            {
                var bulletText = StripMarkdownEmphasis(line[2..].Trim());
                if (!string.IsNullOrWhiteSpace(bulletText))
                {
                    currentItems.Add(bulletText);
                }
                continue;
            }

            var paragraph = StripMarkdownEmphasis(line);
            if (!string.IsNullOrWhiteSpace(paragraph))
            {
                currentItems.Add(paragraph);
            }
        }

        FlushSection();
        return sections;
    }

    private static string NormalizeCategoryKey(string heading)
    {
        var lower = heading.Trim().TrimEnd(':').ToLowerInvariant();
        if (lower.Contains("added") || lower.Contains("new")) return "Added";
        if (lower.Contains("changed") || lower.Contains("improved") || lower.Contains("updated")) return "Changed";
        if (lower.Contains("fixed") || lower.Contains("bug")) return "Fixed";
        if (lower.Contains("removed") || lower.Contains("deprecated")) return "Removed";
        return "General";
    }

    private static string StripMarkdownEmphasis(string text)
    {
        return text
            .Replace("**", string.Empty, StringComparison.Ordinal)
            .Replace("__", string.Empty, StringComparison.Ordinal)
            .Replace("`", string.Empty, StringComparison.Ordinal)
            .Trim();
    }

    private static HttpClient CreateDefaultHttpClient() => new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private sealed class GitHubReleaseDto
    {
        [JsonPropertyName("tag_name")]
        public string? TagName { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }

        [JsonPropertyName("published_at")]
        public DateTimeOffset? PublishedAt { get; set; }

        [JsonPropertyName("created_at")]
        public DateTimeOffset? CreatedAt { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("draft")]
        public bool Draft { get; set; }

        [JsonPropertyName("prerelease")]
        public bool Prerelease { get; set; }
    }
}
