using Island.Core.Interfaces;
using Island.Core.Models;

namespace Island.Core.Services;

/// <summary>
/// Thread-safe store for active contextual Focus / Activity items.
/// </summary>
public sealed class ActivityCoordinator : IActivityCoordinator
{
    private readonly List<IslandActivityItem> _items = [];
    private readonly Lock _gate = new();

    public IReadOnlyList<IslandActivityItem> ActiveItems
    {
        get
        {
            lock (_gate)
            {
                return _items.ToArray();
            }
        }
    }

    public IslandActivityItem? PrimaryActivity
    {
        get
        {
            lock (_gate)
            {
                return _items.FirstOrDefault();
            }
        }
    }

    public event EventHandler? ActivitiesChanged;

    public void PublishOrUpdate(IslandActivityItem item)
    {
        ArgumentNullException.ThrowIfNull(item);

        lock (_gate)
        {
            var index = _items.FindIndex(existing => string.Equals(existing.Id, item.Id, StringComparison.Ordinal));
            if (index >= 0)
            {
                _items[index] = item;
            }
            else
            {
                _items.Add(item);
            }

            _items.Sort(static (a, b) =>
            {
                var priorityCompare = b.Priority.CompareTo(a.Priority);
                return priorityCompare != 0 ? priorityCompare : b.CreatedAt.CompareTo(a.CreatedAt);
            });
        }

        ActivitiesChanged?.Invoke(this, EventArgs.Empty);
    }

    public bool Dismiss(string id)
    {
        bool removed;
        lock (_gate)
        {
            removed = _items.RemoveAll(item => string.Equals(item.Id, id, StringComparison.Ordinal)) > 0;
        }

        if (removed)
        {
            ActivitiesChanged?.Invoke(this, EventArgs.Empty);
        }

        return removed;
    }

    public void Clear()
    {
        bool hadItems;
        lock (_gate)
        {
            hadItems = _items.Count > 0;
            _items.Clear();
        }

        if (hadItems)
        {
            ActivitiesChanged?.Invoke(this, EventArgs.Empty);
        }
    }
}
