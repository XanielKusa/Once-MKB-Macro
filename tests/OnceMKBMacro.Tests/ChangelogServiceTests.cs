using System.Net;
using System.Net.Http;
using System.Text;
using OnceMKBMacro.Services;

namespace OnceMKBMacro.Tests;

public class ChangelogServiceTests
{
    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _handler;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> handler)
        {
            _handler = handler;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            return Task.FromResult(_handler(request));
        }
    }

    public async Task FetchReleasesAsync_ParsesNewestFirstAndSkipsDrafts()
    {
        const string json = """
        [
          {
            "tag_name": "v0.1",
            "name": "Once MKB Macro V0.1",
            "published_at": "2026-12-09T01:00:00Z",
            "html_url": "https://github.com/XanielKusa/Once-MKB-Macro/releases/tag/v0.1",
            "draft": false,
            "prerelease": false,
            "body": "### Added\n- Initial release"
          },
          {
            "tag_name": "v0.3-draft",
            "name": "Draft Release",
            "published_at": "2026-12-12T01:00:00Z",
            "draft": true,
            "body": "### Added\n- Secret"
          },
          {
            "tag_name": "v0.2",
            "name": "Once MKB Macro V0.2",
            "published_at": "2026-12-10T01:00:00Z",
            "html_url": "https://github.com/XanielKusa/Once-MKB-Macro/releases/tag/v0.2",
            "draft": false,
            "prerelease": false,
            "body": "### Added\n- In-App Changelog\n### Fixed\n- Tray tooltip"
          }
        ]
        """;

        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        }));

        var service = new ChangelogService(client);
        var result = await service.FetchReleasesAsync();

        TestAssert.True(result.IsSuccess);
        TestAssert.Null(result.ErrorMessage);
        TestAssert.Equal(2, result.Releases.Count);

        TestAssert.Equal("v0.2", result.Releases[0].TagName);
        TestAssert.True(result.Releases[0].IsLatest);
        TestAssert.Equal("v0.1", result.Releases[1].TagName);
        TestAssert.False(result.Releases[1].IsLatest);
    }

    public async Task FetchReleasesAsync_WhenEmptyArray_ReturnsEmptySuccess()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("[]", Encoding.UTF8, "application/json")
        }));

        var service = new ChangelogService(client);
        var result = await service.FetchReleasesAsync();

        TestAssert.True(result.IsSuccess);
        TestAssert.Null(result.ErrorMessage);
        TestAssert.Empty(result.Releases);
    }

    public async Task FetchReleasesAsync_WhenNetworkFails_ReturnsFriendlyError()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            throw new HttpRequestException("No internet connection")));

        var service = new ChangelogService(client);
        var result = await service.FetchReleasesAsync();

        TestAssert.False(result.IsSuccess);
        TestAssert.NotNull(result.ErrorMessage);
        TestAssert.True(result.ErrorMessage!.Contains("GitHub", StringComparison.OrdinalIgnoreCase));
        TestAssert.Empty(result.Releases);
    }

    public async Task FetchReleasesAsync_WhenRateLimited_ReturnsFriendlyError()
    {
        using var client = new HttpClient(new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.Forbidden)));

        var service = new ChangelogService(client);
        var result = await service.FetchReleasesAsync();

        TestAssert.False(result.IsSuccess);
        TestAssert.NotNull(result.ErrorMessage);
        TestAssert.True(result.ErrorMessage!.Contains("rate limit", StringComparison.OrdinalIgnoreCase));
    }

    public void ParseMarkdownSections_ExtractsCategorizedBullets()
    {
        const string markdown = """
        Summary line before headings.

        ### Added
        - **In-app Changelog** viewer
        * Mouse clicker mode

        ### Fixed
        - Space bar recording focus bug

        ### Removed
        - Legacy placeholder
        """;

        var sections = ChangelogService.ParseMarkdownSections(markdown);
        TestAssert.Equal(4, sections.Count);

        TestAssert.Equal("General", sections[0].CategoryKey);
        TestAssert.Equal("Summary line before headings.", sections[0].Items[0]);

        TestAssert.Equal("Added", sections[1].CategoryKey);
        TestAssert.Equal(2, sections[1].Items.Count);
        TestAssert.Equal("In-app Changelog viewer", sections[1].Items[0]);
        TestAssert.Equal("Mouse clicker mode", sections[1].Items[1]);

        TestAssert.Equal("Fixed", sections[2].CategoryKey);
        TestAssert.Equal("Space bar recording focus bug", sections[2].Items[0]);

        TestAssert.Equal("Removed", sections[3].CategoryKey);
        TestAssert.Equal("Legacy placeholder", sections[3].Items[0]);
    }
}
