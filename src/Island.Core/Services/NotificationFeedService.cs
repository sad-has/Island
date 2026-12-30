using Island.Core.Interfaces;
using Island.Core.Models;

namespace Island.Core.Services;

/// <summary>
/// Thread-safe, deduplicating notification store supporting optional Focus/Activity forwarding.
/// </summary>
public sealed class NotificationFeedService : INotificationFeedService, IDisposable
{
    private const int MaxStoredNotifications = 50;

    private readonly IActivityCoordinator _activityCoordinator;
    private readonly List<AppNotificationItem> _items = [];
    private readonly Dictionary<string, DateTimeOffset> _recentDedupeKeys = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _expiryTokens = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private bool _disposed;

    public IReadOnlyList<AppNotificationItem> Items
    {
        get
        {
            lock (_gate)
            {
                return _items.ToArray();
            }
        }
    }

    public event EventHandler? NotificationsChanged;

    public NotificationFeedService(IActivityCoordinator activityCoordinator)
    {
        _activityCoordinator = activityCoordinator;
    }

    public bool Publish(AppNotificationItem item, TimeSpan? autoExpire = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ObjectDisposedException.ThrowIf(_disposed, this);

        var now = DateTimeOffset.UtcNow;
        var dedupeKey = string.IsNullOrWhiteSpace(item.DeduplicationKey)
            ? $"{item.AppName}|{item.Title}|{item.Message}"
            : item.DeduplicationKey;

        lock (_gate)
        {
            // Suppress identical duplicate notifications within a 15-second window.
            if (_recentDedupeKeys.TryGetValue(dedupeKey, out var lastSeen) &&
                now - lastSeen < TimeSpan.FromSeconds(15))
            {
                return false;
            }

            _recentDedupeKeys[dedupeKey] = now;
            PruneStaleDedupeKeys(now);

            _items.RemoveAll(existing => string.Equals(existing.Id, item.Id, StringComparison.Ordinal));
            _items.Insert(0, item);

            while (_items.Count > MaxStoredNotifications)
            {
                var last = _items[^1];
                _items.RemoveAt(_items.Count - 1);
                CancelExpiry_NoLock(last.Id);
            }

            if (autoExpire is { } ttl && ttl > TimeSpan.Zero)
            {
                ScheduleExpiry_NoLock(item.Id, ttl);
            }
        }

        _activityCoordinator.PublishOrUpdate(new IslandActivityItem(
            Id: $"notif:{item.Id}",
            SourceModuleId: item.SourceModuleId ?? "notifications",
            Title: string.IsNullOrWhiteSpace(item.Title) ? item.AppName : $"{item.AppName}: {item.Title}",
            Subtitle: item.Message,
            Priority: 5,
            Duration: autoExpire));

        NotificationsChanged?.Invoke(this, EventArgs.Empty);
        return true;
    }

    public bool Dismiss(string id)
    {
        bool removed;
        lock (_gate)
        {
            CancelExpiry_NoLock(id);
            removed = _items.RemoveAll(i => string.Equals(i.Id, id, StringComparison.Ordinal)) > 0;
        }

        _activityCoordinator.Dismiss($"notif:{id}");

        if (removed)
        {
            NotificationsChanged?.Invoke(this, EventArgs.Empty);
        }

        return removed;
    }

    public void Clear()
    {
        List<string> removedIds;
        lock (_gate)
        {
            removedIds = _items.Select(i => i.Id).ToList();
            foreach (var cts in _expiryTokens.Values)
            {
                cts.Cancel();
                cts.Dispose();
            }

            _expiryTokens.Clear();
            _items.Clear();
        }

        foreach (var id in removedIds)
        {
            _activityCoordinator.Dismiss($"notif:{id}");
        }

        if (removedIds.Count > 0)
        {
            NotificationsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void ScheduleExpiry_NoLock(string id, TimeSpan ttl)
    {
        CancelExpiry_NoLock(id);
        var cts = new CancellationTokenSource();
        _expiryTokens[id] = cts;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(ttl, cts.Token).ConfigureAwait(false);
                _activityCoordinator.Dismiss($"notif:{id}");
                lock (_gate)
                {
                    if (_expiryTokens.TryGetValue(id, out var current) && ReferenceEquals(current, cts))
                    {
                        _expiryTokens.Remove(id);
                    }
                }
                cts.Dispose();
            }
            catch (OperationCanceledException)
            {
                // Cancelled explicitly on dismissal or disposal.
            }
        });
    }

    private void CancelExpiry_NoLock(string id)
    {
        if (_expiryTokens.Remove(id, out var existing))
        {
            existing.Cancel();
            existing.Dispose();
        }
    }

    private void PruneStaleDedupeKeys(DateTimeOffset now)
    {
        if (_recentDedupeKeys.Count < 100)
        {
            return;
        }

        var expired = _recentDedupeKeys
            .Where(kvp => now - kvp.Value > TimeSpan.FromMinutes(2))
            .Select(kvp => kvp.Key)
            .ToArray();

        foreach (var key in expired)
        {
            _recentDedupeKeys.Remove(key);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        lock (_gate)
        {
            foreach (var cts in _expiryTokens.Values)
            {
                cts.Cancel();
                cts.Dispose();
            }

            _expiryTokens.Clear();
        }
    }
}
