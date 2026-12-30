using Island.Modules.SystemMonitor.Models;

namespace Island.Modules.SystemMonitor.Services;

/// <summary>
/// Samples CPU, memory, disk, battery, network throughput, uptime, and optional hardware sensors.
/// </summary>
public interface ISystemMetricsService : IDisposable
{
    SystemMetricsSnapshot? Latest { get; }
    void Start();
    void Stop();
    void SetActivePollingRate(bool highFrequency);
    Task<SystemMetricsSnapshot> SampleNowAsync(CancellationToken cancellationToken = default);
    event EventHandler<SystemMetricsSnapshot>? MetricsUpdated;
}
