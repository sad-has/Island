using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Fetches and caches synchronized LRC lyrics for active media tracks without requiring paid API keys.
/// </summary>
public interface ILyricsService
{
    Task<LyricsTrackData?> GetLyricsAsync(
        string artist,
        string title,
        string? album = null,
        TimeSpan? duration = null,
        CancellationToken cancellationToken = default);
}
