namespace Island.Modules.QuickActions.Services;

/// <summary>
/// Controls Windows master audio endpoint volume and mute state via Core Audio COM APIs.
/// </summary>
public interface IAudioControlService
{
    bool IsSupported { get; }
    int GetVolumePercent();
    bool IsMuted();
    void SetVolumePercent(int percent);
    void SetMuted(bool muted);
}
