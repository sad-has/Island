namespace Island.Modules.QuickActions.Services;

/// <summary>
/// Immutable snapshot of the active Windows default render endpoint's audio support, volume, and mute state.
/// </summary>
public sealed record AudioEndpointState(
    bool IsSupported,
    int VolumePercent,
    bool IsMuted);

/// <summary>
/// Controls and observes Windows master audio endpoint volume and mute state via Core Audio COM APIs.
/// </summary>
public interface IAudioControlService
{
    bool IsSupported { get; }
    AudioEndpointState CurrentState { get; }

    event EventHandler<AudioEndpointState>? AudioStateChanged;

    int GetVolumePercent();
    bool IsMuted();
    void SetVolumePercent(int percent);
    void SetMuted(bool muted);
    void StartMonitoring();
    void StopMonitoring();
    void Refresh();
}
