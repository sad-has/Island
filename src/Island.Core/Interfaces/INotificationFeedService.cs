using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Shared notification feed allowing modules and OS listeners to publish, dedupe, and dismiss temporary alerts.
/// </summary>
public interface INotificationFeedService
{
    IReadOnlyList<AppNotificationItem> Items { get; }
    bool Publish(AppNotificationItem item, TimeSpan? autoExpire = null);
    bool Dismiss(string id);
    void Clear();
    event EventHandler? NotificationsChanged;
}
