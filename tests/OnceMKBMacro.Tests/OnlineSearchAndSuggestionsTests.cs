using System.Net;
using System.Net.Http;
using System.Text;
using OnceMKBMacro.Models;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class OnlineSearchAndSuggestionsTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(_responder(request));
    }

    public async Task OnlineGameSearch_AggregatesProvidersAndMultipleIcons()
    {
        using var handler = new StubHttpMessageHandler(req =>
        {
            var host = req.RequestUri!.Host;
            if (host.Contains("steampowered.com"))
            {
                return JsonOk("""{"total":1,"items":[{"id":39210,"name":"FINAL FANTASY XIV Online","tiny_image":"https://cdn.example/steam_ffxiv.jpg"}]}""");
            }

            if (host.Contains("itunes.apple.com"))
            {
                return JsonOk("""{"resultCount":1,"results":[{"trackName":"Final Fantasy XIV","primaryGenreName":"Games","artworkUrl100":"https://cdn.example/itunes_ffxiv.png","trackViewUrl":"https://apps.apple.com/app/1"}]}""");
            }

            return JsonOk("""{"query":{"pages":{"1":{"title":"Final Fantasy XIV","description":"2013 MMORPG","fullurl":"https://en.wikipedia.org/wiki/Final_Fantasy_XIV","thumbnail":{"source":"https://cdn.example/wiki_ffxiv.png"}}}}}""");
        });

        using var http = new HttpClient(handler);
        var service = new OnlineGameSearchService(http);

        var response = await service.SearchGamesAsync("Final Fantasy XIV");
        TestAssert.True(response.Succeeded);
        TestAssert.True(response.Results.Count >= 1);

        var first = response.Results[0];
        TestAssert.True(first.IconOptions.Count >= 2, $"Expected multiple icon choices aggregated across providers, got {first.IconOptions.Count}.");
    }

    public async Task OnlineGameSearch_WhenOffline_ReturnsFriendlyWarning()
    {
        using var handler = new StubHttpMessageHandler(_ => throw new HttpRequestException("Network unreachable"));
        using var http = new HttpClient(handler);
        var service = new OnlineGameSearchService(http);

        var response = await service.SearchGamesAsync("RuneScape");
        TestAssert.False(response.Succeeded);
        TestAssert.Empty(response.Results);
        TestAssert.NotNull(response.WarningOrError);
    }

    public async Task OnlinePresetSuggestions_ReturnsSourceLinksAndHonestVerificationLabels()
    {
        using var handler = new StubHttpMessageHandler(req =>
        {
            var host = req.RequestUri!.Host;
            if (host.Contains("pcgamingwiki.com"))
            {
                return JsonOk("""{"query":{"search":[{"title":"Cookie Clicker","snippet":"Idle game supporting left click every 50 ms for rapid clicking."}]}}""");
            }

            if (host.Contains("api.github.com"))
            {
                return JsonOk("""{"items":[{"full_name":"user/cookie-macro","description":"Helper scripts for Cookie Clicker","html_url":"https://github.com/user/cookie-macro","stargazers_count":42}]}""");
            }

            return JsonOk("""{"query":{"pages":{"1":{"title":"Cookie Clicker","description":"2013 incremental game","extract":"Cookie Clicker is a 2013 incremental game.","fullurl":"https://en.wikipedia.org/wiki/Cookie_Clicker"}}}}""");
        });

        using var http = new HttpClient(handler);
        var service = new OnlinePresetSuggestionService(http);

        var response = await service.GetSuggestionsAsync("Cookie Clicker");
        TestAssert.True(response.Succeeded);
        TestAssert.True(response.Suggestions.Count >= 3);
        TestAssert.True(response.Suggestions.All(s => !string.IsNullOrWhiteSpace(s.SourceUrl)));

        var extracted = response.Suggestions.FirstOrDefault(s =>
            s.VerificationStatus == SuggestionVerificationStatus.ExtractedFromCommunitySource);
        TestAssert.NotNull(extracted);
        TestAssert.NotNull(extracted!.SuggestedMouse);
        TestAssert.Equal(50, extracted.SuggestedMouse!.Milliseconds);
        TestAssert.True(extracted.VerificationBadge.Contains("UNVERIFIED", StringComparison.OrdinalIgnoreCase));
    }

    private static HttpResponseMessage JsonOk(string json) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(json, Encoding.UTF8, "application/json")
    };
}
