using System.Windows;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Modules.SystemMonitor.Models;
using Island.Modules.SystemMonitor.Services;

namespace Island.Modules.SystemMonitor.ViewModels;

/// <summary>
/// ViewModel rendering live CPU, RAM, GPU, temperature, disk, battery, network, uptime, and sparklines.
/// </summary>
public sealed partial class SystemMonitorModuleViewModel : ObservableObject, IDisposable
{
    private const int SparklineCapacity = 24;
    private const double SparklineWidth = 176;
    private const double SparklineHeight = 28;

    private readonly ISystemMetricsService _metricsService;
    private readonly ISettingsService _settingsService;
    private readonly Queue<double> _cpuHistory = new();

    [ObservableProperty]
    private double _cpuPercent;

    [ObservableProperty]
    private string _cpuText = "0%";

    [ObservableProperty]
    private double _ramPercent;

    [ObservableProperty]
    private string _ramText = "--";

    [ObservableProperty]
    private string _gpuText = "Unavailable";

    [ObservableProperty]
    private string _temperaturesText = "Unavailable";

    [ObservableProperty]
    private double _diskPercent;

    [ObservableProperty]
    private string _diskText = "--";

    [ObservableProperty]
    private string _batteryText = "--";

    [ObservableProperty]
    private string _networkText = "↓ 0 KB/s  ↑ 0 KB/s";

    [ObservableProperty]
    private string _uptimeText = "--";

    [ObservableProperty]
    private bool _enableHardwareSensors;

    [ObservableProperty]
    private PointCollection _cpuSparklinePoints = [];

    public SystemMonitorModuleViewModel(ISystemMetricsService metricsService, ISettingsService settingsService)
    {
        _metricsService = metricsService;
        _settingsService = settingsService;
        _metricsService.MetricsUpdated += OnMetricsUpdated;
        _settingsService.SettingsChanged += OnSettingsChanged;

        EnableHardwareSensors = _settingsService.Current.EnableHardwareSensors;
        if (_metricsService.Latest is { } latest)
        {
            ApplySnapshot(latest);
        }
    }

    [RelayCommand]
    private async Task ToggleHardwareSensorsAsync()
    {
        var updated = _settingsService.Current.Clone();
        updated.EnableHardwareSensors = !updated.EnableHardwareSensors;
        await _settingsService.SaveAsync(updated);
        var sample = await _metricsService.SampleNowAsync();
        RunOnUi(() => ApplySnapshot(sample));
    }

    [RelayCommand]
    private async Task RefreshNowAsync()
    {
        var sample = await _metricsService.SampleNowAsync();
        RunOnUi(() => ApplySnapshot(sample));
    }

    private void OnMetricsUpdated(object? sender, SystemMetricsSnapshot snapshot)
    {
        RunOnUi(() => ApplySnapshot(snapshot));
    }

    private void OnSettingsChanged(object? sender, IslandSettings settings)
    {
        RunOnUi(() => EnableHardwareSensors = settings.EnableHardwareSensors);
    }

    private void ApplySnapshot(SystemMetricsSnapshot s)
    {
        EnableHardwareSensors = _settingsService.Current.EnableHardwareSensors;
        CpuPercent = s.CpuPercent;
        CpuText = $"{s.CpuPercent:F0}%";
        RamPercent = s.RamPercent;
        RamText = $"{s.RamPercent:F0}% ({s.RamUsedGb:F1}/{s.RamTotalGb:F1} GB)";

        GpuText = s.GpuPercent.HasValue ? $"{s.GpuPercent.Value:F0}%" : "Unavailable";

        var cpuTempPart = s.CpuTemperatureC.HasValue ? $"CPU {s.CpuTemperatureC.Value:F0}°C" : "CPU Unavailable";
        var gpuTempPart = s.GpuTemperatureC.HasValue ? $"GPU {s.GpuTemperatureC.Value:F0}°C" : "GPU Unavailable";
        TemperaturesText = (!s.CpuTemperatureC.HasValue && !s.GpuTemperatureC.HasValue)
            ? "Unavailable"
            : $"{cpuTempPart} • {gpuTempPart}";

        DiskPercent = s.DiskPercent;
        DiskText = s.DiskSummary;
        BatteryText = s.BatterySummary;
        NetworkText = $"↓ {FormatRate(s.NetworkDownKbps)}  ↑ {FormatRate(s.NetworkUpKbps)}";
        UptimeText = FormatUptime(s.Uptime);

        _cpuHistory.Enqueue(s.CpuPercent);
        while (_cpuHistory.Count > SparklineCapacity)
        {
            _cpuHistory.Dequeue();
        }

        CpuSparklinePoints = BuildSparkline(_cpuHistory);
    }

    private static PointCollection BuildSparkline(IEnumerable<double> values)
    {
        var arr = values.ToArray();
        var points = new PointCollection(arr.Length);
        if (arr.Length == 0)
        {
            return points;
        }

        var step = arr.Length > 1 ? SparklineWidth / (arr.Length - 1) : SparklineWidth;
        for (var i = 0; i < arr.Length; i++)
        {
            var x = i * step;
            var normalized = Math.Clamp(arr[i] / 100.0, 0.0, 1.0);
            var y = SparklineHeight - (normalized * (SparklineHeight - 4)) - 2;
            points.Add(new Point(x, y));
        }

        points.Freeze();
        return points;
    }

    private static string FormatRate(double kbps) =>
        kbps >= 1024 ? $"{kbps / 1024.0:F1} MB/s" : $"{kbps:F0} KB/s";

    private static string FormatUptime(TimeSpan u) =>
        u.Days > 0 ? $"{u.Days}d {u.Hours}h {u.Minutes}m" : $"{u.Hours}h {u.Minutes}m";

    private static void RunOnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(action);
    }

    public void Dispose()
    {
        _metricsService.MetricsUpdated -= OnMetricsUpdated;
        _settingsService.SettingsChanged -= OnSettingsChanged;
    }
}
