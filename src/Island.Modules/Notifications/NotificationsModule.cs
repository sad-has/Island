using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Core.Modules;
using Island.Modules.Notifications.Services;
using Island.Modules.Notifications.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Island.Modules.Notifications;

/// <summary>
/// Registers the deduplicating Notifications feed and Windows toast bridge module.
/// </summary>
public sealed class NotificationsModule : IIslandModule, IModulePanelContributor
{
    private IWindowsNotificationBridge? _bridge;
    private INotificationFeedService? _feedService;

    public ModuleDescriptor Descriptor { get; } = new(
        Id: "notifications",
        DisplayName: "Notifications",
        Description: "Deduplicated notification cards with configurable duration and Windows toast bridge",
        Version: "1.0.0",
        DefaultOrder: 50,
        EnabledByDefault: true);

    public ModuleNavigationTab NavigationTab { get; } = new(
        Id: "notifications",
        Label: "Alerts",
        IconGeometry: "M 6,1 A 4,4 0 0 1 10,5 V 8 L 11,10 H 1 L 2,8 V 5 A 4,4 0 0 1 6,1 Z",
        Order: 50,
        IsModuleBacked: true);

    public Uri ResourceDictionaryUri { get; } =
        new("pack://application:,,,/Island.Modules.Notifications;component/Views/NotificationsModuleTemplates.xaml", UriKind.Absolute);

    public void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<IWindowsNotificationBridge, WindowsNotificationBridge>();
        services.AddTransient<NotificationsModuleViewModel>();
        services.AddSingleton<IModulePanelContributor>(this);
    }

    public async Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        _feedService = serviceProvider.GetRequiredService<INotificationFeedService>();
        _bridge = serviceProvider.GetRequiredService<IWindowsNotificationBridge>();
        await _bridge.InitializeAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        _bridge?.Dispose();
        return Task.CompletedTask;
    }

    public object CreatePanelViewModel(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<NotificationsModuleViewModel>();

    public string? GetOverviewBadge()
    {
        var count = _feedService?.Items.Count ?? 0;
        return count == 0 ? "Clear" : $"{count} active";
    }
}
