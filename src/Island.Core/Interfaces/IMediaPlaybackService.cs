using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Observes Windows Global System Media Transport Controls (SMTC) sessions and playback timelines.
/// </summary>
public interface IMediaPlaybackService
{
    MediaPlaybackSnapshot CurrentSession { get; }

    event EventHandler<MediaPlaybackSnapshot>? PlaybackChanged;

    Task StartAsync(CancellationToken cancellationToken = default);
    void Stop();
}
