namespace Island.Modules.Notifications.Services;

public enum NotificationBridgeStatus
{
    Disabled = 0,
    Connected = 1,
    PermissionDenied = 2,
    UnsupportedUnpackaged = 3
}

/// <summary>
/// Bridges Windows application toast notifications into ISLAND's notification feed where supported.
/// </summary>
public interface IWindowsNotificationBridge : IDisposable
{
    NotificationBridgeStatus Status { get; }
    string StatusMessage { get; }
    Task InitializeAsync(CancellationToken cancellationToken = default);
    void Stop();
    Task<NotificationBridgeStatus> RequestAccessAndSyncAsync(CancellationToken cancellationToken = default);
    void DismissSystemNotification(string feedItemId);
    event EventHandler? StatusChanged;
}
