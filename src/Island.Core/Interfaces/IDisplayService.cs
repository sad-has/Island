using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Enumerates connected displays and resolves DPI-aware monitor geometry.
/// </summary>
public interface IDisplayService : IDisposable
{
    IReadOnlyList<DisplayMonitorInfo> GetMonitors();
    DisplayMonitorInfo GetTargetMonitor(string? preferredDeviceName);
    DisplayMonitorInfo? GetNextMonitor(string? currentDeviceName);
    event EventHandler? DisplaysChanged;
}
