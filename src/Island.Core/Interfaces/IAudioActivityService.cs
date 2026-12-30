using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Monitors system-wide Windows audio output to drive real-time collapsed waveform visualization.
/// </summary>
public interface IAudioActivityService
{
    AudioActivitySnapshot CurrentSnapshot { get; }

    event EventHandler<AudioActivitySnapshot>? AudioActivityChanged;

    void StartMonitoring();
    void StopMonitoring();
}
