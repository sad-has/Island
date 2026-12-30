namespace Island.Core.Models;

/// <summary>
/// Real-time snapshot of system-wide desktop audio playback activity and perceptual peak energy.
/// </summary>
public sealed record AudioActivitySnapshot(
    bool IsAudioPlaying,
    double NormalizedPeakLevel);

/// <summary>
/// Active Windows media transport session snapshot including interpolated timeline metadata.
/// </summary>
public sealed record MediaPlaybackSnapshot(
    bool IsActive,
    bool IsPlaying,
    bool IsSpotify,
    string AppId,
    string Title,
    string Artist,
    string Album,
    TimeSpan Position,
    TimeSpan Duration,
    DateTimeOffset PositionTimestamp)
{
    public static MediaPlaybackSnapshot Inactive { get; } = new(
        IsActive: false,
        IsPlaying: false,
        IsSpotify: false,
        AppId: string.Empty,
        Title: string.Empty,
        Artist: string.Empty,
        Album: string.Empty,
        Position: TimeSpan.Zero,
        Duration: TimeSpan.Zero,
        PositionTimestamp: DateTimeOffset.MinValue);

    /// <summary>
    /// Computes the estimated current playback position accounting for elapsed time while playing.
    /// </summary>
    public TimeSpan GetEffectivePosition(DateTimeOffset utcNow)
    {
        if (!IsActive)
        {
            return TimeSpan.Zero;
        }

        var pos = Position < TimeSpan.Zero ? TimeSpan.Zero : Position;
        if (IsPlaying && PositionTimestamp > DateTimeOffset.MinValue && utcNow > PositionTimestamp)
        {
            var elapsed = utcNow - PositionTimestamp;
            // Guard against stale OS timeline stamps from far in the past.
            if (elapsed < TimeSpan.FromMinutes(30))
            {
                pos += elapsed;
            }
        }

        if (Duration > TimeSpan.Zero && pos > Duration)
        {
            return Duration;
        }

        return pos;
    }

    /// <summary>
    /// Compact display title combining track and primary artist cleanly.
    /// </summary>
    public string FormatTrackDisplay()
    {
        if (string.IsNullOrWhiteSpace(Title))
        {
            return string.IsNullOrWhiteSpace(Artist) ? string.Empty : Artist.Trim();
        }

        if (string.IsNullOrWhiteSpace(Artist))
        {
            return Title.Trim();
        }

        return $"{Title.Trim()} — {Artist.Trim()}";
    }
}

/// <summary>
/// Single timestamped line parsed from LRC synchronized lyrics.
/// </summary>
public sealed record LyricLine(TimeSpan Timestamp, string Text);

/// <summary>
/// Resolved track lyrics payload supporting synchronized LRC timestamps and plain fallback.
/// </summary>
public sealed record LyricsTrackData(
    string Artist,
    string Title,
    bool IsInstrumental,
    IReadOnlyList<LyricLine> SyncedLines,
    string? PlainLyrics = null);
