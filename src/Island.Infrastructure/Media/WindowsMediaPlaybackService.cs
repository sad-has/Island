using System.Runtime.InteropServices;
using Island.Core.Interfaces;
using Island.Core.Models;
using Microsoft.Extensions.Logging;
using Windows.Media.Control;

namespace Island.Infrastructure.Media;

/// <summary>
/// Event-driven Windows Global System Media Transport Controls (SMTC) watcher prioritizing
/// active Spotify and media playback metadata plus timeline timestamps.
/// </summary>
public sealed class WindowsMediaPlaybackService : IMediaPlaybackService, IDisposable
{
    private readonly ILogger<WindowsMediaPlaybackService> _logger;
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private readonly List<GlobalSystemMediaTransportControlsSession> _trackedSessions = [];

    private GlobalSystemMediaTransportControlsSessionManager? _sessionManager;
    private string _lastTrackSignature = string.Empty;
    private DateTimeOffset _lastTrackFallbackStamp = DateTimeOffset.MinValue;
    private bool _running;
    private bool _disposed;

    public MediaPlaybackSnapshot CurrentSession { get; private set; } = MediaPlaybackSnapshot.Inactive;

    public event EventHandler<MediaPlaybackSnapshot>? PlaybackChanged;

    public WindowsMediaPlaybackService(ILogger<WindowsMediaPlaybackService> logger)
    {
        _logger = logger;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed || _running)
        {
            return;
        }

        try
        {
            _running = true;
            _sessionManager = await GlobalSystemMediaTransportControlsSessionManager
                .RequestAsync()
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            if (!_running || _disposed)
            {
                return;
            }

            _sessionManager.SessionsChanged += OnSessionsChanged;
            RebindTrackedSessions();
            await RefreshSnapshotAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            _running = false;
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException or PlatformNotSupportedException or InvalidOperationException)
        {
            _running = false;
            _logger.LogInformation(ex, "Windows SMTC media session monitoring unavailable on this system.");
        }
    }

    public void Stop()
    {
        _running = false;
        if (_sessionManager is not null)
        {
            _sessionManager.SessionsChanged -= OnSessionsChanged;
            _sessionManager = null;
        }

        DetachTrackedSessions();
        PublishIfChanged(MediaPlaybackSnapshot.Inactive);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Stop();
        _refreshGate.Dispose();
    }

    private void OnSessionsChanged(GlobalSystemMediaTransportControlsSessionManager sender, SessionsChangedEventArgs args)
    {
        if (!_running || _disposed)
        {
            return;
        }

        RebindTrackedSessions();
        _ = RefreshSnapshotSafeAsync();
    }

    private void OnSessionUpdated(GlobalSystemMediaTransportControlsSession sender, object args)
    {
        if (!_running || _disposed)
        {
            return;
        }

        _ = RefreshSnapshotSafeAsync();
    }

    private void RebindTrackedSessions()
    {
        DetachTrackedSessions();

        var manager = _sessionManager;
        if (manager is null || !_running || _disposed)
        {
            return;
        }

        try
        {
            var sessions = manager.GetSessions();
            foreach (var session in sessions)
            {
                session.MediaPropertiesChanged += OnSessionUpdated;
                session.PlaybackInfoChanged += OnSessionUpdated;
                session.TimelinePropertiesChanged += OnSessionUpdated;
                _trackedSessions.Add(session);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Unable to enumerate Windows SMTC sessions.");
        }
    }

    private void DetachTrackedSessions()
    {
        foreach (var session in _trackedSessions)
        {
            try
            {
                session.MediaPropertiesChanged -= OnSessionUpdated;
                session.PlaybackInfoChanged -= OnSessionUpdated;
                session.TimelinePropertiesChanged -= OnSessionUpdated;
            }
            catch
            {
                // Ignore COM teardown races when media app closes.
            }
        }

        _trackedSessions.Clear();
    }

    private async Task RefreshSnapshotSafeAsync()
    {
        try
        {
            await RefreshSnapshotAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Failed refreshing SMTC playback state.");
        }
    }

    private async Task RefreshSnapshotAsync(CancellationToken cancellationToken)
    {
        if (_disposed)
        {
            return;
        }

        await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!_running || _disposed || _sessionManager is null)
            {
                PublishIfChanged(MediaPlaybackSnapshot.Inactive);
                return;
            }

            IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions;
            try
            {
                sessions = _sessionManager.GetSessions();
            }
            catch
            {
                PublishIfChanged(MediaPlaybackSnapshot.Inactive);
                return;
            }

            var currentActive = SafeGetCurrentSession(_sessionManager);
            var selected = SelectPreferredSession(sessions, currentActive);
            if (selected is null)
            {
                _lastTrackSignature = string.Empty;
                PublishIfChanged(MediaPlaybackSnapshot.Inactive);
                return;
            }

            var snapshot = await BuildSnapshotAsync(selected, cancellationToken).ConfigureAwait(false);
            PublishIfChanged(snapshot);
        }
        finally
        {
            _refreshGate.Release();
        }
    }

    private static GlobalSystemMediaTransportControlsSession? SafeGetCurrentSession(GlobalSystemMediaTransportControlsSessionManager manager)
    {
        try
        {
            return manager.GetCurrentSession();
        }
        catch
        {
            return null;
        }
    }

    private static GlobalSystemMediaTransportControlsSession? SelectPreferredSession(
        IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions,
        GlobalSystemMediaTransportControlsSession? currentActive)
    {
        if (sessions.Count == 0)
        {
            return null;
        }

        GlobalSystemMediaTransportControlsSession? playingSpotify = null;
        GlobalSystemMediaTransportControlsSession? playingOther = null;
        GlobalSystemMediaTransportControlsSession? pausedSpotify = null;

        foreach (var session in sessions)
        {
            bool isPlaying;
            string appId;
            try
            {
                appId = session.SourceAppUserModelId ?? string.Empty;
                var info = session.GetPlaybackInfo();
                isPlaying = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            }
            catch
            {
                continue;
            }

            var isSpotify = IsSpotifyAppId(appId);
            if (isPlaying && isSpotify)
            {
                playingSpotify ??= session;
            }
            else if (isPlaying)
            {
                playingOther ??= session;
            }
            else if (isSpotify)
            {
                pausedSpotify ??= session;
            }
        }

        return playingSpotify ?? playingOther ?? pausedSpotify ?? currentActive ?? sessions[0];
    }

    private async Task<MediaPlaybackSnapshot> BuildSnapshotAsync(
        GlobalSystemMediaTransportControlsSession session,
        CancellationToken cancellationToken)
    {
        string appId;
        GlobalSystemMediaTransportControlsSessionPlaybackInfo playbackInfo;
        GlobalSystemMediaTransportControlsSessionTimelineProperties timeline;
        GlobalSystemMediaTransportControlsSessionMediaProperties mediaProps;

        try
        {
            appId = session.SourceAppUserModelId ?? string.Empty;
            playbackInfo = session.GetPlaybackInfo();
            timeline = session.GetTimelineProperties();
            mediaProps = await session.TryGetMediaPropertiesAsync().AsTask(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return MediaPlaybackSnapshot.Inactive;
        }

        var title = mediaProps?.Title?.Trim() ?? string.Empty;
        var artist = mediaProps?.Artist?.Trim() ?? string.Empty;
        var album = mediaProps?.AlbumTitle?.Trim() ?? string.Empty;
        var isPlaying = playbackInfo.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var isSpotify = IsSpotifyAppId(appId);
        var duration = timeline.EndTime > timeline.StartTime ? timeline.EndTime - timeline.StartTime : TimeSpan.Zero;
        var rawPos = timeline.Position > timeline.StartTime ? timeline.Position - timeline.StartTime : TimeSpan.Zero;
        if (duration > TimeSpan.Zero && rawPos > duration)
        {
            rawPos = duration;
        }

        var trackSignature = $"{appId}|{title}|{artist}";
        if (!string.Equals(trackSignature, _lastTrackSignature, StringComparison.Ordinal))
        {
            _lastTrackSignature = trackSignature;
            _lastTrackFallbackStamp = DateTimeOffset.UtcNow;
        }

        var stamp = timeline.LastUpdatedTime.Year >= 2020
            ? timeline.LastUpdatedTime.ToUniversalTime()
            : _lastTrackFallbackStamp;

        return new MediaPlaybackSnapshot(
            IsActive: !string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(artist),
            IsPlaying: isPlaying,
            IsSpotify: isSpotify,
            AppId: appId,
            Title: title,
            Artist: artist,
            Album: album,
            Position: rawPos,
            Duration: duration,
            PositionTimestamp: stamp);
    }

    private void PublishIfChanged(MediaPlaybackSnapshot snapshot)
    {
        var prev = CurrentSession;
        if (prev.IsActive == snapshot.IsActive &&
            prev.IsPlaying == snapshot.IsPlaying &&
            prev.IsSpotify == snapshot.IsSpotify &&
            string.Equals(prev.AppId, snapshot.AppId, StringComparison.Ordinal) &&
            string.Equals(prev.Title, snapshot.Title, StringComparison.Ordinal) &&
            string.Equals(prev.Artist, snapshot.Artist, StringComparison.Ordinal) &&
            Math.Abs((prev.Position - snapshot.Position).TotalMilliseconds) < 250 &&
            prev.PositionTimestamp == snapshot.PositionTimestamp)
        {
            return;
        }

        CurrentSession = snapshot;
        PlaybackChanged?.Invoke(this, snapshot);
    }

    public static bool IsSpotifyAppId(string? appId) =>
        !string.IsNullOrWhiteSpace(appId) &&
        appId.Contains("spotify", StringComparison.OrdinalIgnoreCase);
}
