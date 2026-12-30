using Island.Core.Models;
using Island.Core.Modules;
using Island.Modules.Clipboard.Services;
using Island.Modules.Clipboard.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Island.Modules.Clipboard;

/// <summary>
/// Registers the privacy-first Clipboard history module and its UI panel contribution.
/// </summary>
public sealed class ClipboardModule : IIslandModule, IModulePanelContributor
{
    private IClipboardHistoryService? _historyService;

    public ModuleDescriptor Descriptor { get; } = new(
        Id: "clipboard",
        DisplayName: "Clipboard",
        Description: "Event-driven clipboard history with text & image previews and opt-in persistence",
        Version: "1.0.0",
        DefaultOrder: 10,
        EnabledByDefault: true);

    public ModuleNavigationTab NavigationTab { get; } = new(
        Id: "clipboard",
        Label: "Clipboard",
        IconGeometry: "M 3,2 H 9 V 11 H 3 Z",
        Order: 10,
        IsModuleBacked: true);

    public Uri ResourceDictionaryUri { get; } =
        new("pack://application:,,,/Island.Modules.Clipboard;component/Views/ClipboardModuleTemplates.xaml", UriKind.Absolute);

    public void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<IClipboardStorageService, SqliteClipboardStorageService>();
        services.AddSingleton<IClipboardHistoryService, ClipboardHistoryService>();
        services.AddTransient<ClipboardModuleViewModel>();
        services.AddSingleton<IModulePanelContributor>(this);
    }

    public async Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        _historyService = serviceProvider.GetRequiredService<IClipboardHistoryService>();
        await _historyService.InitializeAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task ShutdownAsync(CancellationToken cancellationToken = default)
    {
        _historyService?.StopListening();
        return Task.CompletedTask;
    }

    public object CreatePanelViewModel(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<ClipboardModuleViewModel>();

    public string? GetOverviewBadge()
    {
        if (_historyService is null)
        {
            return null;
        }

        return _historyService.IsPaused ? "Paused" : $"{_historyService.Entries.Count} items";
    }
}
