using Island.Core.Models;
using Island.Core.Modules;
using Island.Modules.SystemMonitor.Services;
using Island.Modules.SystemMonitor.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Island.Modules.SystemMonitor;

/// <summary>
/// Registers the low-overhead Windows System Monitor module.
/// </summary>
public sealed class SystemMonitorModule : IIslandModule, IModulePanelContributor
{
    private ISystemMetricsService? _metricsService;

    public ModuleDescriptor Descriptor { get; } = new(
        Id: "system-monitor",
        DisplayName: "System Monitor",
        Description: "Real-time CPU, memory, disk, battery, network, uptime, and optional hardware sensors",
        Version: "1.0.0",
        DefaultOrder: 30,
        EnabledByDefault: true);

    public ModuleNavigationTab NavigationTab { get; } = new(
        Id: "system-monitor",
        Label: "System",
        IconGeometry: "M 1,6 H 4 L 5,2 L 7,10 L 8,6 H 11",
        Order: 30,
        IsModuleBacked: true);

    public Uri ResourceDictionaryUri { get; } =
        new("pack://application:,,,/Island.Modules.SystemMonitor;component/Views/SystemMonitorModuleTemplates.xaml", UriKind.Absolute);

    public void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<ISystemMetricsService, NativeSystemMetricsService>();
        services.AddTransient<SystemMonitorModuleViewModel>();
        services.AddSingleton<IModulePanelContributor>(this);
    }

    public Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        _metricsService = serviceProvider.GetRequiredService<ISystemMetricsService>();
        _metricsService.Start();
        return Task.CompletedTask;
    }

    public Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        _metricsService?.Dispose();
        return Task.CompletedTask;
    }

    public object CreatePanelViewModel(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<SystemMonitorModuleViewModel>();

    public string? GetOverviewBadge()
    {
        var snap = _metricsService?.Latest;
        return snap is null ? "Sampling..." : $"CPU {snap.CpuPercent:F0}% • RAM {snap.RamPercent:F0}%";
    }

    public void OnPanelVisibilityChanged(bool isVisible)
    {
        _metricsService?.SetActivePollingRate(isVisible);
    }
}
