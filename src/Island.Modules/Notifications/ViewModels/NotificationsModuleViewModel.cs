using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Modules.Notifications.Services;

namespace Island.Modules.Notifications.ViewModels;

/// <summary>
/// ViewModel for displaying, dismissing, and configuring temporary notification cards.
/// </summary>
public sealed partial class NotificationsModuleViewModel : ObservableObject, IDisposable
{
    private readonly INotificationFeedService _feedService;
    private readonly IWindowsNotificationBridge _bridge;
    private readonly ISettingsService _settingsService;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private string _listenerStatusMessage = string.Empty;

    [ObservableProperty]
    private bool _showWindowsSettingsShortcut;

    [ObservableProperty]
    private int _durationSeconds = 5;

    public ObservableCollection<AppNotificationItem> Notifications { get; } = [];

    public NotificationsModuleViewModel(
        INotificationFeedService feedService,
        IWindowsNotificationBridge bridge,
        ISettingsService settingsService)
    {
        _feedService = feedService;
        _bridge = bridge;
        _settingsService = settingsService;

        _feedService.NotificationsChanged += OnChanged;
        _bridge.StatusChanged += OnChanged;
        _settingsService.SettingsChanged += OnSettingsChanged;

        Refresh();
    }

    [RelayCommand]
    private void DismissItem(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return;
        }

        _bridge.DismissSystemNotification(id);
        _feedService.Dismiss(id);
    }

    [RelayCommand]
    private void ClearAll()
    {
        foreach (var item in _feedService.Items)
        {
            _bridge.DismissSystemNotification(item.Id);
        }

        _feedService.Clear();
    }

    [RelayCommand]
    private Task RetryBridgeAsync() => _bridge.RequestAccessAndSyncAsync();

    [RelayCommand]
    private void OpenWindowsNotificationSettings()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:notifications") { UseShellExecute = true });
        }
        catch
        {
            // Ignore OS URI launch errors safely.
        }
    }

    private void OnChanged(object? sender, EventArgs e) => RunOnUi(Refresh);
    private void OnSettingsChanged(object? sender, IslandSettings e) => RunOnUi(Refresh);

    private void Refresh()
    {
        DurationSeconds = _settingsService.Current.NotificationDurationSeconds;
        ListenerStatusMessage = _bridge.StatusMessage;
        ShowWindowsSettingsShortcut = _bridge.Status != NotificationBridgeStatus.Connected;

        Notifications.Clear();
        foreach (var item in _feedService.Items)
        {
            Notifications.Add(item);
        }

        IsEmpty = Notifications.Count == 0;
    }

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
        _feedService.NotificationsChanged -= OnChanged;
        _bridge.StatusChanged -= OnChanged;
        _settingsService.SettingsChanged -= OnSettingsChanged;
    }
}
