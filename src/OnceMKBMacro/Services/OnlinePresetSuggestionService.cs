using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Discovers online community references and game information from PCGamingWiki, GitHub, and Wikipedia
/// via public JSON APIs without HTML scraping. Never fabricates unverified community settings.
/// </summary>
public sealed class OnlinePresetSuggestionService : IOnlinePresetSuggestionService
{
    public const string StandardDisclaimerBanner =
        "Suggestions come from public APIs (PCGamingWiki, GitHub, Wikipedia). " +
        "Once MKB Macro never invents verified community timings — review sources and confirm before applying.";

    private static readonly Regex HtmlTagRegex = new("<[^>]+>", RegexOptions.Compiled);
    private static readonly Regex IntervalMsRegex = new(@"\b(\d{2,4})\s*ms\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex KeyMentionRegex = new(@"\b(?:press|spam|hold|key)\s+([A-Z0-9])\b", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private readonly HttpClient _httpClient;

    public OnlinePresetSuggestionService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? SharedHttpClient;
    }

    public async Task<OnlineSuggestionsResponse> GetSuggestionsAsync(string gameName, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(gameName))
        {
            return new OnlineSuggestionsResponse(
                true,
                Array.Empty<OnlinePresetSuggestion>(),
                StandardDisclaimerBanner,
                null);
        }

        var trimmed = gameName.Trim();

        var pcgwTask = QueryPcGamingWikiAsync(trimmed, cancellationToken);
        var githubTask = QueryGitHubAsync(trimmed, cancellationToken);
        var wikiTask = QueryWikipediaAsync(trimmed, cancellationToken);

        await Task.WhenAll(pcgwTask, githubTask, wikiTask).ConfigureAwait(false);

        var pcgw = await pcgwTask.ConfigureAwait(false);
        var github = await githubTask.ConfigureAwait(false);
        var wiki = await wikiTask.ConfigureAwait(false);

        if (!pcgw.Succeeded && !github.Succeeded && !wiki.Succeeded)
        {
            return new OnlineSuggestionsResponse(
                false,
                Array.Empty<OnlinePresetSuggestion>(),
                StandardDisclaimerBanner,
                "Unable to reach online sources right now. Check your internet connection or configure your preset manually.");
        }

        var suggestions = new List<OnlinePresetSuggestion>();
        suggestions.AddRange(github.Suggestions);
        suggestions.AddRange(pcgw.Suggestions);
        suggestions.AddRange(wiki.Suggestions);

        // If online sources identified the game genre but had no explicit interval values,
        // optionally offer one clearly labeled unverified starting template (never claimed as community-verified).
        if (!suggestions.Any(s => s.HasApplicablePreset) && wiki.GenreHint is not null)
        {
            var template = BuildUnverifiedGenreTemplate(trimmed, wiki.GenreHint, wiki.GenreSourceUrl);
            if (template is not null)
            {
                suggestions.Add(template);
            }
        }

        return new OnlineSuggestionsResponse(true, suggestions, StandardDisclaimerBanner, null);
    }

    private async Task<ProviderSuggestionsResult> QueryPcGamingWikiAsync(string gameName, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://www.pcgamingwiki.com/w/api.php?action=query&list=search&srsearch={Uri.EscapeDataString(gameName)}&srlimit=4&format=json";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("OnceMKBMacro/1.0");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ProviderSuggestionsResult.Failed();
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var dto = JsonSerializer.Deserialize<WikiSearchDto>(json, JsonOptions);
            var list = new List<OnlinePresetSuggestion>();

            foreach (var item in dto?.Query?.Search ?? Enumerable.Empty<WikiSearchItemDto>())
            {
                if (string.IsNullOrWhiteSpace(item.Title))
                {
                    continue;
                }

                var pageTitle = item.Title.Trim();
                var articleUrl = $"https://www.pcgamingwiki.com/wiki/{Uri.EscapeDataString(pageTitle.Replace(' ', '_'))}";
                var cleanSnippet = CleanHtmlSnippet(item.Snippet);

                list.Add(BuildSuggestionFromSnippet(
                    title: $"PCGamingWiki: {pageTitle}",
                    description: string.IsNullOrWhiteSpace(cleanSnippet)
                        ? "PCGamingWiki page covering input, keybindings, and technical notes."
                        : cleanSnippet,
                    sourceName: "PCGamingWiki",
                    sourceUrl: articleUrl,
                    rawTextToInspect: cleanSnippet));
            }

            return ProviderSuggestionsResult.Ok(list);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return ProviderSuggestionsResult.Failed();
        }
    }

    private async Task<ProviderSuggestionsResult> QueryGitHubAsync(string gameName, CancellationToken cancellationToken)
    {
        try
        {
            var q = $"{gameName} (macro OR autoclicker OR keybind)";
            var url = $"https://api.github.com/search/repositories?q={Uri.EscapeDataString(q)}&sort=stars&per_page=5";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("OnceMKBMacro/1.0");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ProviderSuggestionsResult.Failed();
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var dto = JsonSerializer.Deserialize<GitHubRepoSearchDto>(json, JsonOptions);
            var list = new List<OnlinePresetSuggestion>();

            foreach (var repo in dto?.Items ?? Enumerable.Empty<GitHubRepoDto>())
            {
                if (string.IsNullOrWhiteSpace(repo.FullName) || string.IsNullOrWhiteSpace(repo.HtmlUrl))
                {
                    continue;
                }

                var desc = string.IsNullOrWhiteSpace(repo.Description)
                    ? $"Community repository ({repo.StargazersCount:N0} ★)"
                    : $"{repo.Description.Trim()} ({repo.StargazersCount:N0} ★)";

                list.Add(BuildSuggestionFromSnippet(
                    title: $"GitHub: {repo.FullName.Trim()}",
                    description: desc,
                    sourceName: "GitHub Repositories",
                    sourceUrl: repo.HtmlUrl.Trim(),
                    rawTextToInspect: repo.Description));
            }

            return ProviderSuggestionsResult.Ok(list);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return ProviderSuggestionsResult.Failed();
        }
    }

    private async Task<WikiSuggestionsResult> QueryWikipediaAsync(string gameName, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://en.wikipedia.org/w/api.php?action=query&generator=search&gsrsearch={Uri.EscapeDataString(gameName + " video game")}&gsrlimit=3&prop=extracts|description|info&exintro=1&explaintext=1&exchars=320&inprop=url&format=json";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("OnceMKBMacro/1.0");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return new WikiSuggestionsResult(false, Array.Empty<OnlinePresetSuggestion>(), null, null);
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("query", out var queryEl) ||
                !queryEl.TryGetProperty("pages", out var pagesEl))
            {
                return new WikiSuggestionsResult(true, Array.Empty<OnlinePresetSuggestion>(), null, null);
            }

            var list = new List<OnlinePresetSuggestion>();
            string? genreHint = null;
            string? genreUrl = null;

            foreach (var prop in pagesEl.EnumerateObject())
            {
                var page = prop.Value;
                var title = page.TryGetProperty("title", out var tEl) ? tEl.GetString() : null;
                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                var desc = page.TryGetProperty("description", out var dEl) ? dEl.GetString() : null;
                var extract = page.TryGetProperty("extract", out var exEl) ? exEl.GetString() : null;
                var fullUrl = page.TryGetProperty("fullurl", out var uEl) ? uEl.GetString() : null;

                var combined = $"{desc} {extract}".Trim();
                if (genreHint is null)
                {
                    genreHint = DetectGenreHint(combined);
                    genreUrl = fullUrl;
                }

                list.Add(new OnlinePresetSuggestion(
                    Title: $"Wikipedia: {title.Trim()}",
                    Description: string.IsNullOrWhiteSpace(extract) ? (desc ?? "Game overview article.") : extract.Trim(),
                    SourceName: "Wikipedia",
                    SourceUrl: fullUrl,
                    VerificationStatus: SuggestionVerificationStatus.ReferenceOnly,
                    VerificationBadge: "REFERENCE ONLY",
                    Disclaimer: "Background game information only; does not prescribe specific macro timings.",
                    SuggestedKeyboard: null,
                    SuggestedMouse: null,
                    ExtractedSnippet: null));
            }

            return new WikiSuggestionsResult(true, list, genreHint, genreUrl);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return new WikiSuggestionsResult(false, Array.Empty<OnlinePresetSuggestion>(), null, null);
        }
    }

    private static OnlinePresetSuggestion BuildSuggestionFromSnippet(
        string title,
        string description,
        string sourceName,
        string? sourceUrl,
        string? rawTextToInspect)
    {
        KeyboardPresetConfig? extractedKeyboard = null;
        MousePresetConfig? extractedMouse = null;
        string? snippet = null;

        if (!string.IsNullOrWhiteSpace(rawTextToInspect))
        {
            var msMatch = IntervalMsRegex.Match(rawTextToInspect);
            var keyMatch = KeyMentionRegex.Match(rawTextToInspect);
            var mentionsLeftClick = rawTextToInspect.Contains("left click", StringComparison.OrdinalIgnoreCase);
            var mentionsRightClick = rawTextToInspect.Contains("right click", StringComparison.OrdinalIgnoreCase);

            var parsedMs = msMatch.Success && int.TryParse(msMatch.Groups[1].Value, out var msVal)
                ? Math.Clamp(msVal, IntervalCalculator.MinimumIntervalMs, 60000)
                : (int?)null;

            if (keyMatch.Success && char.IsLetterOrDigit(keyMatch.Groups[1].Value[0]))
            {
                var ch = char.ToUpperInvariant(keyMatch.Groups[1].Value[0]);
                extractedKeyboard = new KeyboardPresetConfig
                {
                    TargetKey = KeyBindingFactory.FromVirtualKey(ch),
                    Milliseconds = parsedMs ?? 150,
                    RandomOffsetEnabled = true,
                    RandomOffsetMs = 15
                };
                snippet = rawTextToInspect;
            }
            else if (mentionsLeftClick || mentionsRightClick)
            {
                extractedMouse = new MousePresetConfig
                {
                    MouseButton = mentionsRightClick ? MouseButtonKind.Right : MouseButtonKind.Left,
                    MouseClickType = MouseClickType.Single,
                    Milliseconds = parsedMs ?? 100,
                    RandomOffsetEnabled = true,
                    RandomOffsetMs = 15
                };
                snippet = rawTextToInspect;
            }
        }

        if (extractedKeyboard is not null || extractedMouse is not null)
        {
            return new OnlinePresetSuggestion(
                Title: title,
                Description: description,
                SourceName: sourceName,
                SourceUrl: sourceUrl,
                VerificationStatus: SuggestionVerificationStatus.ExtractedFromCommunitySource,
                VerificationBadge: "EXTRACTED FROM TEXT — UNVERIFIED",
                Disclaimer: "Extracted from public text snippet. Verify this matches your game's rules and keybinds before using.",
                SuggestedKeyboard: extractedKeyboard,
                SuggestedMouse: extractedMouse,
                ExtractedSnippet: snippet);
        }

        return new OnlinePresetSuggestion(
            Title: title,
            Description: description,
            SourceName: sourceName,
            SourceUrl: sourceUrl,
            VerificationStatus: SuggestionVerificationStatus.ReferenceOnly,
            VerificationBadge: "COMMUNITY REFERENCE",
            Disclaimer: "External community link for manual review. No exact intervals were extracted from the summary.",
            SuggestedKeyboard: null,
            SuggestedMouse: null,
            ExtractedSnippet: null);
    }

    private static OnlinePresetSuggestion? BuildUnverifiedGenreTemplate(string gameName, string genreHint, string? sourceUrl)
    {
        if (genreHint == "Idle / Clicker")
        {
            return new OnlinePresetSuggestion(
                Title: $"Starting Template ({genreHint}) for {gameName}",
                Description: "Conservative mouse auto-clicker starting template (Left Click every 100 ms ± 15 ms).",
                SourceName: "Local Genre Template (Unverified)",
                SourceUrl: sourceUrl,
                VerificationStatus: SuggestionVerificationStatus.UnverifiedStartingPoint,
                VerificationBadge: "UNVERIFIED STARTING TEMPLATE",
                Disclaimer: "No verified community interval was found online. This is an unverified starting template — adjust freely.",
                SuggestedKeyboard: null,
                SuggestedMouse: new MousePresetConfig
                {
                    MouseButton = MouseButtonKind.Left,
                    MouseClickType = MouseClickType.Single,
                    Milliseconds = 100,
                    RandomOffsetEnabled = true,
                    RandomOffsetMs = 15
                },
                ExtractedSnippet: null);
        }

        if (genreHint == "MMORPG / Action RPG")
        {
            return new OnlinePresetSuggestion(
                Title: $"Starting Template ({genreHint}) for {gameName}",
                Description: "Conservative interact/ability key template (F key every 250 ms ± 25 ms).",
                SourceName: "Local Genre Template (Unverified)",
                SourceUrl: sourceUrl,
                VerificationStatus: SuggestionVerificationStatus.UnverifiedStartingPoint,
                VerificationBadge: "UNVERIFIED STARTING TEMPLATE",
                Disclaimer: "No verified community interval was found online. This is an unverified starting template — verify your in-game interact key.",
                SuggestedKeyboard: new KeyboardPresetConfig
                {
                    TargetKey = KeyBindingFactory.DefaultTargetKey,
                    Milliseconds = 250,
                    RandomOffsetEnabled = true,
                    RandomOffsetMs = 25
                },
                SuggestedMouse: null,
                ExtractedSnippet: null);
        }

        return null;
    }

    private static string? DetectGenreHint(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        if (text.Contains("incremental", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("clicker", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("idle game", StringComparison.OrdinalIgnoreCase))
        {
            return "Idle / Clicker";
        }

        if (text.Contains("MMORPG", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("massively multiplayer", StringComparison.OrdinalIgnoreCase) ||
            text.Contains("action role-playing", StringComparison.OrdinalIgnoreCase))
        {
            return "MMORPG / Action RPG";
        }

        return null;
    }

    private static string CleanHtmlSnippet(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var stripped = HtmlTagRegex.Replace(html, string.Empty);
        return WebUtility.HtmlDecode(stripped).Trim();
    }

    private sealed record ProviderSuggestionsResult(bool Succeeded, IReadOnlyList<OnlinePresetSuggestion> Suggestions)
    {
        public static ProviderSuggestionsResult Ok(IReadOnlyList<OnlinePresetSuggestion> items) => new(true, items);
        public static ProviderSuggestionsResult Failed() => new(false, Array.Empty<OnlinePresetSuggestion>());
    }

    private sealed record WikiSuggestionsResult(
        bool Succeeded,
        IReadOnlyList<OnlinePresetSuggestion> Suggestions,
        string? GenreHint,
        string? GenreSourceUrl);

    private sealed class WikiSearchDto
    {
        [JsonPropertyName("query")]
        public WikiQueryDto? Query { get; set; }
    }

    private sealed class WikiQueryDto
    {
        [JsonPropertyName("search")]
        public List<WikiSearchItemDto>? Search { get; set; }
    }

    private sealed class WikiSearchItemDto
    {
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        [JsonPropertyName("snippet")]
        public string? Snippet { get; set; }
    }

    private sealed class GitHubRepoSearchDto
    {
        [JsonPropertyName("items")]
        public List<GitHubRepoDto>? Items { get; set; }
    }

    private sealed class GitHubRepoDto
    {
        [JsonPropertyName("full_name")]
        public string? FullName { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("stargazers_count")]
        public int StargazersCount { get; set; }
    }
}
