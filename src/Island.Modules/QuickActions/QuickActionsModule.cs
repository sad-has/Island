using Island.Core.Models;
using Island.Core.Modules;
using Island.Modules.QuickActions.Services;
using Island.Modules.QuickActions.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Island.Modules.QuickActions;

/// <summary>
/// Registers the Quick Actions module (volume, brightness, screenshot capture, and configurable shortcuts).
/// </summary>
public sealed class QuickActionsModule : IIslandModule, IModulePanelContributor
{
    private IAudioControlService? _audioService;

    public ModuleDescriptor Descriptor { get; } = new(
        Id: "quick-actions",
        DisplayName: "Quick Actions",
        Description: "Master volume, display brightness where supported, screenshots, and custom shortcuts",
        Version: "1.0.0",
        DefaultOrder: 40,
        EnabledByDefault: true);

    public ModuleNavigationTab NavigationTab { get; } = new(
        Id: "quick-actions",
        Label: "Actions",
        IconGeometry: "M 6,1 L 2,7 H 6 L 5,11 L 10,5 H 6 Z",
        Order: 40,
        IsModuleBacked: true);

    public Uri ResourceDictionaryUri { get; } =
        new("pack://application:,,,/Island.Modules.QuickActions;component/Views/QuickActionsModuleTemplates.xaml", UriKind.Absolute);

    public void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<IAudioControlService, CoreAudioService>();
        services.AddSingleton<IBrightnessService, Win32BrightnessService>();
        services.AddSingleton<IScreenshotService, ScreenCaptureService>();
        services.AddSingleton<IShortcutLauncherService, WindowsShortcutLauncherService>();
        services.AddTransient<QuickActionsModuleViewModel>();
        services.AddSingleton<IModulePanelContributor>(this);
    }

    public Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        _audioService = serviceProvider.GetRequiredService<IAudioControlService>();
        return Task.CompletedTask;
    }

    public Task ShutdownAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public object CreatePanelViewModel(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<QuickActionsModuleViewModel>();

    public string? GetOverviewBadge()
    {
        if (_audioService is null || !_audioService.IsSupported)
        {
            return null;
        }

        return _audioService.IsMuted() ? "Muted" : $"Vol {_audioService.GetVolumePercent()}%";
    }
}
