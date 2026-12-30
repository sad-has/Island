using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Core.Services;
using Microsoft.Extensions.Logging;

namespace Island.Infrastructure.Media;

/// <summary>
/// Free, keyless synchronized LRC lyrics client backed by LRCLIB with local in-memory caching,
/// normalized title fallback, and graceful offline handling.
/// </summary>
public sealed partial class LrclibLyricsService : ILyricsService, IDisposable
{
    private const int MaxCacheEntries = 80;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly ILogger<LrclibLyricsService> _logger;
    private readonly ConcurrentDictionary<string, CachedLyricsEntry> _cache = new(StringComparer.OrdinalIgnoreCase);

    [GeneratedRegex(@"\s*(?:\((?:feat\.|ft\.|with|remaster(?:ed)?|deluxe|explicit|mono|stereo|live)[^)]*\)|\[(?:feat\.|ft\.|remaster(?:ed)?|deluxe|explicit)[^\]]*\]|-\s*(?:remaster(?:ed)?|single|live|acoustic|deluxe|radio edit).*)$", RegexOptions.Compiled | RegexOptions.IgnoreCase)]
    private static partial Regex NoiseSuffixRegex();

    private sealed record CachedLyricsEntry(LyricsTrackData? Data, DateTimeOffset CachedAt);

    public LrclibLyricsService(
        ILogger<LrclibLyricsService> logger,
        HttpClient? httpClient = null)
    {
        _logger = logger;
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
        {
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ISLAND-Desktop/1.0 (+https://github.com/sad-has/Island)");
        }
    }

    public async Task<LyricsTrackData?> GetLyricsAsync(
        string artist,
        string title,
        string? album = null,
        TimeSpan? duration = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var cleanArtist = artist?.Trim() ?? string.Empty;
        var cleanTitle = title.Trim();
        var durationSec = duration is { TotalSeconds: >= 1 } d ? (int)Math.Round(d.TotalSeconds) : 0;
        var cacheKey = $"{cleanArtist.ToLowerInvariant()}|{cleanTitle.ToLowerInvariant()}|{durationSec}";

        if (_cache.TryGetValue(cacheKey, out var cached) &&
            DateTimeOffset.UtcNow - cached.CachedAt < TimeSpan.FromHours(6))
        {
            return cached.Data;
        }

        try
        {
            // 1. Exact lookup via /api/get
            var payload = await TryGetExactAsync(cleanArtist, cleanTitle, album, durationSec, cancellationToken).ConfigureAwait(false);

            // 2. Retry with normalized Spotify title/primary artist if remaster/featuring suffixes prevented an exact match
            if (payload is null)
            {
                var normalizedTitle = CleanTrackTitle(cleanTitle);
                var primaryArtist = ExtractPrimaryArtist(cleanArtist);
                if (!string.Equals(normalizedTitle, cleanTitle, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(primaryArtist, cleanArtist, StringComparison.OrdinalIgnoreCase))
                {
                    payload = await TryGetExactAsync(primaryArtist, normalizedTitle, album: null, durationSec, cancellationToken).ConfigureAwait(false);
                }

                // 3. Fuzzy search fallback via /api/search picking synced lyrics closest in duration
                payload ??= await TrySearchBestAsync(primaryArtist, normalizedTitle, durationSec, cancellationToken).ConfigureAwait(false);
            }

            var resolved = payload is null ? null : MapToTrackData(payload, cleanArtist, cleanTitle);
            StoreCache(cacheKey, resolved);
            return resolved;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogDebug(ex, "Unable to fetch lyrics for '{Track}' from LRCLIB (offline or unavailable).", cleanTitle);
            return null;
        }
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }

    private async Task<LrclibTrackPayload?> TryGetExactAsync(
        string artist,
        string title,
        string? album,
        int durationSec,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        var query = $"https://lrclib.net/api/get?artist_name={Uri.EscapeDataString(artist)}&track_name={Uri.EscapeDataString(title)}";
        if (!string.IsNullOrWhiteSpace(album))
        {
            query += $"&album_name={Uri.EscapeDataString(album.Trim())}";
        }

        if (durationSec > 0)
        {
            query += $"&duration={durationSec.ToString(CultureInfo.InvariantCulture)}";
        }

        using var response = await _httpClient.GetAsync(query, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        return await JsonSerializer.DeserializeAsync<LrclibTrackPayload>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
    }

    private async Task<LrclibTrackPayload?> TrySearchBestAsync(
        string artist,
        string title,
        int durationSec,
        CancellationToken cancellationToken)
    {
        var queryUrl = string.IsNullOrWhiteSpace(artist)
            ? $"https://lrclib.net/api/search?q={Uri.EscapeDataString(title)}"
            : $"https://lrclib.net/api/search?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}";

        using var response = await _httpClient.GetAsync(queryUrl, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        var items = await JsonSerializer.DeserializeAsync<List<LrclibTrackPayload>>(stream, JsonOptions, cancellationToken).ConfigureAwait(false);
        if (items is null || items.Count == 0)
        {
            return null;
        }

        return items
            .OrderByDescending(x => !string.IsNullOrWhiteSpace(x.SyncedLyrics))
            .ThenByDescending(x => !string.IsNullOrWhiteSpace(x.PlainLyrics))
            .ThenBy(x => durationSec > 0 && x.Duration > 0 ? Math.Abs(x.Duration - durationSec) : 0.0)
            .FirstOrDefault();
    }

    private static LyricsTrackData MapToTrackData(LrclibTrackPayload payload, string fallbackArtist, string fallbackTitle)
    {
        var syncedLines = LrcLyricsParser.Parse(payload.SyncedLyrics);
        return new LyricsTrackData(
            Artist: string.IsNullOrWhiteSpace(payload.ArtistName) ? fallbackArtist : payload.ArtistName.Trim(),
            Title: string.IsNullOrWhiteSpace(payload.TrackName) ? fallbackTitle : payload.TrackName.Trim(),
            IsInstrumental: payload.Instrumental,
            SyncedLines: syncedLines,
            PlainLyrics: string.IsNullOrWhiteSpace(payload.PlainLyrics) ? null : payload.PlainLyrics.Trim());
    }

    private void StoreCache(string key, LyricsTrackData? data)
    {
        if (_cache.Count >= MaxCacheEntries)
        {
            var oldest = _cache.OrderBy(kv => kv.Value.CachedAt).FirstOrDefault().Key;
            if (!string.IsNullOrEmpty(oldest))
            {
                _cache.TryRemove(oldest, out _);
            }
        }

        _cache[key] = new CachedLyricsEntry(data, DateTimeOffset.UtcNow);
    }

    internal static string CleanTrackTitle(string title)
    {
        var cleaned = NoiseSuffixRegex().Replace(title, string.Empty).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? title.Trim() : cleaned;
    }

    internal static string ExtractPrimaryArtist(string artist)
    {
        if (string.IsNullOrWhiteSpace(artist))
        {
            return string.Empty;
        }

        var commaIndex = artist.IndexOf(',');
        var ampIndex = artist.IndexOf(" & ", StringComparison.Ordinal);
        var cut = commaIndex > 0 ? commaIndex : int.MaxValue;
        if (ampIndex > 0 && ampIndex < cut)
        {
            cut = ampIndex;
        }

        return cut < int.MaxValue ? artist[..cut].Trim() : artist.Trim();
    }

    private sealed class LrclibTrackPayload
    {
        public string? TrackName { get; set; }
        public string? ArtistName { get; set; }
        public double Duration { get; set; }
        public bool Instrumental { get; set; }
        public string? PlainLyrics { get; set; }
        public string? SyncedLyrics { get; set; }
    }
}
