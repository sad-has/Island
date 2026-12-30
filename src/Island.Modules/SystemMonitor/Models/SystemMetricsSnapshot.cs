namespace Island.Modules.SystemMonitor.Models;

/// <summary>
/// Point-in-time snapshot of system performance, storage, battery, network, and optional hardware sensors.
/// </summary>
public sealed record SystemMetricsSnapshot(
    double CpuPercent,
    double RamPercent,
    double RamUsedGb,
    double RamTotalGb,
    double? GpuPercent,
    double? CpuTemperatureC,
    double? GpuTemperatureC,
    double DiskPercent,
    string DiskSummary,
    string BatterySummary,
    double NetworkDownKbps,
    double NetworkUpKbps,
    TimeSpan Uptime,
    DateTimeOffset CapturedAt);
