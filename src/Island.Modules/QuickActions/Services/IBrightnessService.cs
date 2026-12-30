namespace Island.Modules.QuickActions.Services;

/// <summary>
/// Controls display brightness via WMI (internal panels) or DDC/CI where supported.
/// </summary>
public interface IBrightnessService
{
    bool IsSupported { get; }
    int? GetBrightnessPercent();
    bool SetBrightnessPercent(int percent);
}
