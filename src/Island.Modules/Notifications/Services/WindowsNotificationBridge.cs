using System.Runtime.InteropServices;
using Island.Core.Interfaces;
using Island.Core.Models;
using Microsoft.Extensions.Logging;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Island.Modules.Notifications.Services;

/// <summary>
/// Safely integrates Windows UserNotificationListener with graceful fallback when running unpackaged or denied.
/// </summary>
public sealed class WindowsNotificationBridge : IWindowsNotificationBridge
{
    private readonly INotificationFeedService _feedService;
    private readonly ISettingsService _settingsService;
    private readonly ILogger<WindowsNotificationBridge> _logger;
    private readonly Dictionary<string, uint> _feedIdToOsId = new(StringComparer.Ordinal);
    private readonly HashSet<uint> _seenOsIds = [];
    private readonly Lock _gate = new();

    private PeriodicTimer? _syncTimer;
    private CancellationTokenSource? _loopCts;
    private Task? _loopTask;
    private UserNotificationListener? _attachedListener;
    private bool _disposed;

    public NotificationBridgeStatus Status { get; private set; } = NotificationBridgeStatus.Disabled;
    public string StatusMessage { get; private set; } = "Notification listener initializing";

    public event EventHandler? StatusChanged;

    public WindowsNotificationBridge(
        INotificationFeedService feedService,
        ISettingsService settingsService,
        ILogger<WindowsNotificationBridge> logger)
    {
        _feedService = feedService;
        _settingsService = settingsService;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (!_settingsService.Current.EnableSystemNotificationListener)
        {
            UpdateStatus(NotificationBridgeStatus.Disabled, "System notification sync is disabled in settings.");
            return;
        }

        await RequestAccessAndSyncAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<NotificationBridgeStatus> RequestAccessAndSyncAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Status;
        }

        if (!_settingsService.Current.EnableSystemNotificationListener)
        {
            StopSyncLoop();
            UpdateStatus(NotificationBridgeStatus.Disabled, "System notification sync is disabled.");
            return Status;
        }

        try
        {
            var listener = UserNotificationListener.Current;
            var access = await listener.RequestAccessAsync().AsTask(cancellationToken).ConfigureAwait(false);

            switch (access)
            {
                case UserNotificationListenerAccessStatus.Allowed:
                    UpdateStatus(NotificationBridgeStatus.Connected, "Connected to Windows Notification Center.");
                    await SyncFromListenerAsync(listener, cancellationToken).ConfigureAwait(false);
                    StartSyncLoop(listener);
                    break;

                case UserNotificationListenerAccessStatus.Denied:
                    StopSyncLoop();
                    UpdateStatus(
                        NotificationBridgeStatus.PermissionDenied,
                        "Windows notification access denied. Grant access in Windows Settings.");
                    break;

                default:
                    StopSyncLoop();
                    UpdateStatus(
                        NotificationBridgeStatus.UnsupportedUnpackaged,
                        "Windows toast mirroring requires MSIX package identity or user notification access; in-app alerts remain active.");
                    break;
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or COMException or InvalidOperationException or PlatformNotSupportedException)
        {
            StopSyncLoop();
            _logger.LogInformation(ex, "UserNotificationListener unavailable in current execution context.");
            UpdateStatus(
                NotificationBridgeStatus.UnsupportedUnpackaged,
                "Windows toast mirroring is unavailable for unpackaged desktop execution; ISLAND alerts remain active.");
        }

        return Status;
    }

    public void DismissSystemNotification(string feedItemId)
    {
        uint osId = 0;
        var hasOsId = false;
        lock (_gate)
        {
            if (_feedIdToOsId.Remove(feedItemId, out osId))
            {
                hasOsId = true;
            }
        }

        if (!hasOsId || Status != NotificationBridgeStatus.Connected)
        {
            return;
        }

        try
        {
            UserNotificationListener.Current.RemoveNotification(osId);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Unable to remove OS notification {OsId}.", osId);
        }
    }

    private void StartSyncLoop(UserNotificationListener listener)
    {
        if (_loopTask is not null)
        {
            return;
        }

        try
        {
            _attachedListener = listener;
            listener.NotificationChanged += OnOsNotificationChanged;
        }
        catch
        {
            // Fallback gracefully to periodic check if event registration is restricted.
        }

        _loopCts = new CancellationTokenSource();
        _syncTimer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        var token = _loopCts.Token;

        _loopTask = Task.Run(async () =>
        {
            try
            {
                while (await _syncTimer.WaitForNextTickAsync(token).ConfigureAwait(false))
                {
                    await SyncFromListenerAsync(listener, token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // Graceful stop.
            }
        }, token);
    }

    private void OnOsNotificationChanged(UserNotificationListener sender, UserNotificationChangedEventArgs args)
    {
        var token = _loopCts?.Token ?? CancellationToken.None;
        if (!token.IsCancellationRequested && !_disposed)
        {
            _ = SyncFromListenerAsync(sender, token);
        }
    }

    private async Task SyncFromListenerAsync(UserNotificationListener listener, CancellationToken cancellationToken)
    {
        try
        {
            var notifications = await listener.GetNotificationsAsync(NotificationKinds.Toast)
                .AsTask(cancellationToken)
                .ConfigureAwait(false);

            var duration = TimeSpan.FromSeconds(_settingsService.Current.NotificationDurationSeconds);

            foreach (var notif in notifications)
            {
                lock (_gate)
                {
                    if (!_seenOsIds.Add(notif.Id))
                    {
                        continue;
                    }
                }

                var appName = notif.AppInfo?.DisplayInfo?.DisplayName ?? "Windows";
                var textElements = notif.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements();
                var texts = textElements?.Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)).ToArray() ?? [];

                var title = texts.Length > 0 ? texts[0] : "Notification";
                var body = texts.Length > 1 ? string.Join(" ", texts.Skip(1)) : string.Empty;
                var feedId = $"win-toast-{notif.Id}";

                lock (_gate)
                {
                    _feedIdToOsId[feedId] = notif.Id;
                }

                _feedService.Publish(
                    new AppNotificationItem(
                        Id: feedId,
                        AppName: appName,
                        Title: title,
                        Message: body,
                        Timestamp: notif.CreationTime,
                        SourceModuleId: "notifications",
                        DeduplicationKey: $"win:{notif.Id}"),
                    autoExpire: duration);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Notification sync tick encountered an error.");
        }
    }

    private void UpdateStatus(NotificationBridgeStatus status, string message)
    {
        Status = status;
        StatusMessage = message;
        StatusChanged?.Invoke(this, EventArgs.Empty);
    }

    private void StopSyncLoop()
    {
        if (_attachedListener is { } attached)
        {
            try
            {
                attached.NotificationChanged -= OnOsNotificationChanged;
            }
            catch
            {
                // Ignore COM cleanup errors on shutdown.
            }

            _attachedListener = null;
        }

        _loopCts?.Cancel();
        _syncTimer?.Dispose();
        _loopCts?.Dispose();
        _loopCts = null;
        _syncTimer = null;
        _loopTask = null;
    }

    public void Stop()
    {
        StopSyncLoop();
        UpdateStatus(NotificationBridgeStatus.Disabled, "Notifications module stopped.");
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        StopSyncLoop();
    }
}
