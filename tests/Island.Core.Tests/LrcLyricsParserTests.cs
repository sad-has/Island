using Island.Core.Models;
using Island.Core.Services;
using Xunit;

namespace Island.Core.Tests;

public sealed class LrcLyricsParserTests
{
    [Fact]
    public void Parse_HandlesMultiTimestampsMillisecondsOffsetsAndSorting()
    {
        const string lrc = """
            [ti:Test Song]
            [ar:Test Artist]
            [offset:500]
            [00:15.20][00:45.500] Repeated chorus line
            [00:05.50] Opening verse line
            [00:22.00]
            [00:24.00]
            """;

        var lines = LrcLyricsParser.Parse(lrc);

        Assert.Equal(4, lines.Count);
        Assert.Equal(TimeSpan.FromSeconds(5.0), lines[0].Timestamp);
        Assert.Equal("Opening verse line", lines[0].Text);
        Assert.Equal(TimeSpan.FromSeconds(14.7), lines[1].Timestamp);
        Assert.Equal("Repeated chorus line", lines[1].Text);
        Assert.Equal(TimeSpan.FromSeconds(21.5), lines[2].Timestamp);
        Assert.Equal(string.Empty, lines[2].Text);
        Assert.Equal(TimeSpan.FromSeconds(45.0), lines[3].Timestamp);
        Assert.Equal("Repeated chorus line", lines[3].Text);
    }

    [Fact]
    public void FindActiveLine_ReturnsExactLineForInterpolatedPosition()
    {
        var lines = LrcLyricsParser.Parse("""
            [00:10.00] First line
            [00:15.50] Second line
            [00:21.00] Third line
            """);

        Assert.Null(LrcLyricsParser.FindActiveLine(lines, TimeSpan.FromSeconds(4.0)));
        Assert.Equal("First line", LrcLyricsParser.FindActiveLine(lines, TimeSpan.FromSeconds(10.0))?.Text);
        Assert.Equal("Second line", LrcLyricsParser.FindActiveLine(lines, TimeSpan.FromSeconds(16.2))?.Text);
        Assert.Equal("Third line", LrcLyricsParser.FindActiveLine(lines, TimeSpan.FromSeconds(30.0))?.Text);
    }

    [Fact]
    public void MediaPlaybackSnapshot_InterpolatesPositionSafelyWhilePlaying()
    {
        var anchor = new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero);
        var playing = new MediaPlaybackSnapshot(
            IsActive: true,
            IsPlaying: true,
            IsSpotify: true,
            AppId: "Spotify.exe",
            Title: "Midnight City",
            Artist: "M83",
            Album: "Hurry Up, We're Dreaming",
            Position: TimeSpan.FromSeconds(30),
            Duration: TimeSpan.FromSeconds(243),
            PositionTimestamp: anchor);

        Assert.Equal(TimeSpan.FromSeconds(42), playing.GetEffectivePosition(anchor.AddSeconds(12)));
        Assert.Equal(TimeSpan.FromSeconds(243), playing.GetEffectivePosition(anchor.AddSeconds(400)));
        Assert.Equal("Midnight City — M83", playing.FormatTrackDisplay());

        var paused = playing with { IsPlaying = false };
        Assert.Equal(TimeSpan.FromSeconds(30), paused.GetEffectivePosition(anchor.AddSeconds(20)));
    }
}
