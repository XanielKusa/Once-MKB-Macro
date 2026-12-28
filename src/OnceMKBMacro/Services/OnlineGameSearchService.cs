using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using OnceMKBMacro.Models;

namespace OnceMKBMacro.Services;

/// <summary>
/// Searches official, no-API-key public catalogs (Steam Store, Apple iTunes Software, and Wikipedia)
/// in parallel to discover matching games and multiple icon candidates without scraping HTML.
/// </summary>
public sealed class OnlineGameSearchService : IOnlineGameSearchService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly HttpClient SharedHttpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(10)
    };

    private readonly HttpClient _httpClient;

    public OnlineGameSearchService(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? SharedHttpClient;
    }

    public async Task<OnlineGameSearchResponse> SearchGamesAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
        {
            return new OnlineGameSearchResponse(true, Array.Empty<OnlineGameSearchResult>(), null);
        }

        var trimmed = query.Trim();

        var steamTask = QuerySteamAsync(trimmed, cancellationToken);
        var itunesTask = QueryITunesAsync(trimmed, cancellationToken);
        var wikiTask = QueryWikipediaAsync(trimmed, cancellationToken);

        await Task.WhenAll(steamTask, itunesTask, wikiTask).ConfigureAwait(false);

        var steam = await steamTask.ConfigureAwait(false);
        var itunes = await itunesTask.ConfigureAwait(false);
        var wiki = await wikiTask.ConfigureAwait(false);

        var anySucceeded = steam.Succeeded || itunes.Succeeded || wiki.Succeeded;
        if (!anySucceeded)
        {
            return new OnlineGameSearchResponse(
                false,
                Array.Empty<OnlineGameSearchResult>(),
                "Could not reach online game databases. You can still type a custom name and choose a local or platform icon.");
        }

        var merged = MergeResults(
            trimmed,
            itunes.Items,
            steam.Items,
            wiki.Items);

        return new OnlineGameSearchResponse(true, merged, null);
    }

    private async Task<ProviderSearchResult> QuerySteamAsync(string query, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://store.steampowered.com/api/storesearch/?term={Uri.EscapeDataString(query)}&l=english&cc=US";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("OnceMKBMacro/1.0");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ProviderSearchResult.Failed();
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var dto = JsonSerializer.Deserialize<SteamStoreSearchDto>(json, JsonOptions);
            var list = new List<RawSearchCandidate>();

            foreach (var item in dto?.Items ?? Enumerable.Empty<SteamItemDto>())
            {
                if (string.IsNullOrWhiteSpace(item.Name))
                {
                    continue;
                }

                var pageUrl = item.Id > 0
                    ? $"https://store.steampowered.com/app/{item.Id}/"
                    : null;

                var icons = new List<GameIconOption>();
                if (!string.IsNullOrWhiteSpace(item.TinyImage))
                {
                    icons.Add(new GameIconOption("Steam", item.TinyImage.Trim(), "Steam Capsule", pageUrl));
                }

                if (item.Id > 0)
                {
                    icons.Add(new GameIconOption(
                        "Steam",
                        $"https://shared.akamai.steamstatic.com/store_item_assets/steam/apps/{item.Id}/header.jpg",
                        "Steam Header",
                        pageUrl));
                }

                list.Add(new RawSearchCandidate(
                    item.Name.Trim(),
                    "PC Game (Steam)",
                    "Steam",
                    pageUrl,
                    icons));
            }

            return ProviderSearchResult.Ok(list);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return ProviderSearchResult.Failed();
        }
    }

    private async Task<ProviderSearchResult> QueryITunesAsync(string query, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://itunes.apple.com/search?term={Uri.EscapeDataString(query)}&entity=software&limit=8";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("OnceMKBMacro/1.0");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ProviderSearchResult.Failed();
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            var dto = JsonSerializer.Deserialize<ITunesSearchDto>(json, JsonOptions);
            var list = new List<RawSearchCandidate>();

            foreach (var item in dto?.Results ?? Enumerable.Empty<ITunesItemDto>())
            {
                if (string.IsNullOrWhiteSpace(item.TrackName))
                {
                    continue;
                }

                var isGame = string.Equals(item.PrimaryGenreName, "Games", StringComparison.OrdinalIgnoreCase) ||
                             (item.Genres?.Any(g => string.Equals(g, "Games", StringComparison.OrdinalIgnoreCase)) ?? false);

                var icons = new List<GameIconOption>();
                var artUrl = !string.IsNullOrWhiteSpace(item.ArtworkUrl512)
                    ? item.ArtworkUrl512.Trim()
                    : item.ArtworkUrl100?.Trim();

                if (!string.IsNullOrWhiteSpace(artUrl))
                {
                    icons.Add(new GameIconOption("App Store", artUrl, "Square App Icon", item.TrackViewUrl));
                }

                var desc = isGame ? "Game (App Store)" : (item.PrimaryGenreName ?? "Software");
                list.Add(new RawSearchCandidate(
                    item.TrackName.Trim(),
                    desc,
                    "App Store",
                    item.TrackViewUrl,
                    icons,
                    PriorityBoost: isGame ? 2 : 0));
            }

            return ProviderSearchResult.Ok(list);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return ProviderSearchResult.Failed();
        }
    }

    private async Task<ProviderSearchResult> QueryWikipediaAsync(string query, CancellationToken cancellationToken)
    {
        try
        {
            var url = $"https://en.wikipedia.org/w/api.php?action=query&generator=search&gsrsearch={Uri.EscapeDataString(query + " game")}&gsrlimit=8&prop=pageimages|description|info&piprop=thumbnail&pithumbsize=128&inprop=url&format=json";
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("OnceMKBMacro/1.0");

            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ProviderSearchResult.Failed();
            }

            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("query", out var queryEl) ||
                !queryEl.TryGetProperty("pages", out var pagesEl))
            {
                return ProviderSearchResult.Ok(Array.Empty<RawSearchCandidate>());
            }

            var list = new List<RawSearchCandidate>();
            foreach (var prop in pagesEl.EnumerateObject())
            {
                var page = prop.Value;
                var title = page.TryGetProperty("title", out var tEl) ? tEl.GetString() : null;
                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                var desc = page.TryGetProperty("description", out var dEl) ? dEl.GetString() : null;
                var fullUrl = page.TryGetProperty("fullurl", out var uEl) ? uEl.GetString() : null;
                string? thumbUrl = null;
                if (page.TryGetProperty("thumbnail", out var thEl) &&
                    thEl.TryGetProperty("source", out var srcEl))
                {
                    thumbUrl = srcEl.GetString();
                }

                var icons = new List<GameIconOption>();
                if (!string.IsNullOrWhiteSpace(thumbUrl))
                {
                    icons.Add(new GameIconOption("Wikipedia", thumbUrl, "Wikipedia Cover", fullUrl));
                }

                list.Add(new RawSearchCandidate(
                    title.Trim(),
                    desc,
                    "Wikipedia",
                    fullUrl,
                    icons));
            }

            return ProviderSearchResult.Ok(list);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch
        {
            return ProviderSearchResult.Failed();
        }
    }

    private static IReadOnlyList<OnlineGameSearchResult> MergeResults(
        string query,
        params IReadOnlyList<RawSearchCandidate>[] providerBatches)
    {
        var grouped = new Dictionary<string, MergedGroup>(StringComparer.OrdinalIgnoreCase);

        foreach (var batch in providerBatches)
        {
            foreach (var candidate in batch)
            {
                var key = NormalizeTitleKey(candidate.Name);
                if (string.IsNullOrWhiteSpace(key))
                {
                    continue;
                }

                if (!grouped.TryGetValue(key, out var group))
                {
                    group = new MergedGroup(
                        candidate.Name,
                        candidate.Description,
                        candidate.Provider,
                        candidate.SourceUrl,
                        ScoreMatch(query, candidate.Name) + candidate.PriorityBoost);
                    grouped[key] = group;
                }
                else
                {
                    if (string.IsNullOrWhiteSpace(group.Description) && !string.IsNullOrWhiteSpace(candidate.Description))
                    {
                        group.Description = candidate.Description;
                    }

                    group.Score = Math.Max(group.Score, ScoreMatch(query, candidate.Name) + candidate.PriorityBoost) + 1;
                }

                foreach (var icon in candidate.Icons)
                {
                    if (group.Icons.All(i => !string.Equals(i.ImageUrl, icon.ImageUrl, StringComparison.OrdinalIgnoreCase)))
                    {
                        group.Icons.Add(icon);
                    }
                }
            }
        }

        return grouped.Values
            .OrderByDescending(g => g.Score)
            .ThenByDescending(g => g.Icons.Count)
            .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .Select(g => new OnlineGameSearchResult(
                g.Name,
                g.Description,
                g.PrimaryProvider,
                g.Icons.FirstOrDefault()?.ImageUrl,
                g.SourceUrl,
                g.Icons))
            .ToList();
    }

    private static string NormalizeTitleKey(string name)
    {
        var chars = name
            .ToLowerInvariant()
            .Where(c => char.IsLetterOrDigit(c) || c == ' ')
            .ToArray();

        return string.Join(' ', new string(chars).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Replace(" online", string.Empty, StringComparison.Ordinal)
            .Replace(" tm", string.Empty, StringComparison.Ordinal)
            .Trim();
    }

    private static int ScoreMatch(string query, string candidate)
    {
        var q = query.Trim();
        if (string.Equals(candidate, q, StringComparison.OrdinalIgnoreCase))
        {
            return 100;
        }

        if (candidate.StartsWith(q, StringComparison.OrdinalIgnoreCase))
        {
            return 60;
        }

        if (candidate.Contains(q, StringComparison.OrdinalIgnoreCase))
        {
            return 35;
        }

        return 10;
    }

    private sealed record RawSearchCandidate(
        string Name,
        string? Description,
        string Provider,
        string? SourceUrl,
        IReadOnlyList<GameIconOption> Icons,
        int PriorityBoost = 0);

    private sealed record ProviderSearchResult(bool Succeeded, IReadOnlyList<RawSearchCandidate> Items)
    {
        public static ProviderSearchResult Ok(IReadOnlyList<RawSearchCandidate> items) => new(true, items);
        public static ProviderSearchResult Failed() => new(false, Array.Empty<RawSearchCandidate>());
    }

    private sealed class MergedGroup
    {
        public string Name { get; }
        public string? Description { get; set; }
        public string PrimaryProvider { get; }
        public string? SourceUrl { get; }
        public int Score { get; set; }
        public List<GameIconOption> Icons { get; } = new();

        public MergedGroup(string name, string? description, string primaryProvider, string? sourceUrl, int score)
        {
            Name = name;
            Description = description;
            PrimaryProvider = primaryProvider;
            SourceUrl = sourceUrl;
            Score = score;
        }
    }

    private sealed class SteamStoreSearchDto
    {
        [JsonPropertyName("items")]
        public List<SteamItemDto>? Items { get; set; }
    }

    private sealed class SteamItemDto
    {
        [JsonPropertyName("id")]
        public int Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("tiny_image")]
        public string? TinyImage { get; set; }
    }

    private sealed class ITunesSearchDto
    {
        [JsonPropertyName("results")]
        public List<ITunesItemDto>? Results { get; set; }
    }

    private sealed class ITunesItemDto
    {
        [JsonPropertyName("trackName")]
        public string? TrackName { get; set; }

        [JsonPropertyName("primaryGenreName")]
        public string? PrimaryGenreName { get; set; }

        [JsonPropertyName("genres")]
        public List<string>? Genres { get; set; }

        [JsonPropertyName("artworkUrl100")]
        public string? ArtworkUrl100 { get; set; }

        [JsonPropertyName("artworkUrl512")]
        public string? ArtworkUrl512 { get; set; }

        [JsonPropertyName("trackViewUrl")]
        public string? TrackViewUrl { get; set; }
    }
}
