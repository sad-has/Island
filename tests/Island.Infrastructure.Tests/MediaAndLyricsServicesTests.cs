using System.Net;
using System.Net.Http;
using System.Text;
using Island.Infrastructure.Media;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Island.Infrastructure.Tests;

public sealed class MediaAndLyricsServicesTests
{
    [Fact]
    public async Task LrclibLyricsService_FetchesCachesAndFallsBackOnNormalizedTitle()
    {
        var callCount = 0;
        var handler = new StubHttpHandler(request =>
        {
            callCount++;
            var url = request.RequestUri?.AbsoluteUri ?? string.Empty;

            if (url.Contains("/api/get?", StringComparison.Ordinal) &&
                url.Contains("Remastered", StringComparison.OrdinalIgnoreCase))
            {
                return new HttpResponseMessage(HttpStatusCode.NotFound);
            }

            if (url.Contains("/api/get?", StringComparison.Ordinal) &&
                url.Contains("Karma%20Police", StringComparison.Ordinal))
            {
                const string json = """
                    {
                      "trackName": "Karma Police",
                      "artistName": "Radiohead",
                      "duration": 261.2,
                      "instrumental": false,
                      "syncedLyrics": "[00:15.23] Karma police, arrest this man\n[00:19.45] He buzzes like a fridge"
                    }
                    """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(json, Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var httpClient = new HttpClient(handler);
        using var service = new LrclibLyricsService(NullLogger<LrclibLyricsService>.Instance, httpClient);

        var first = await service.GetLyricsAsync(
            "Radiohead",
            "Karma Police - Remastered 2017",
            "OK Computer",
            TimeSpan.FromSeconds(261));

        Assert.NotNull(first);
        Assert.False(first.IsInstrumental);
        Assert.Equal(2, first.SyncedLines.Count);
        Assert.Equal("Karma police, arrest this man", first.SyncedLines[0].Text);
        Assert.Equal(2, callCount); // exact miss -> cleaned title hit

        // Second lookup hits in-memory cache with zero HTTP calls
        var second = await service.GetLyricsAsync(
            "Radiohead",
            "Karma Police - Remastered 2017",
            "OK Computer",
            TimeSpan.FromSeconds(261));

        Assert.NotNull(second);
        Assert.Equal(2, callCount);
    }

    [Fact]
    public void WindowsMediaPlaybackService_DetectsSpotifySessionIdsAcrossPackagedAndDesktop()
    {
        Assert.True(WindowsMediaPlaybackService.IsSpotifyAppId("Spotify.exe"));
        Assert.True(WindowsMediaPlaybackService.IsSpotifyAppId("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify"));
        Assert.False(WindowsMediaPlaybackService.IsSpotifyAppId("msedge.exe"));
        Assert.False(WindowsMediaPlaybackService.IsSpotifyAppId(null));
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
