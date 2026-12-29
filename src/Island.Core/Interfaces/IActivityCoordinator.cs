using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Coordinates active contextual events surfaced in the Focus / Activity state.
/// </summary>
public interface IActivityCoordinator
{
    IReadOnlyList<IslandActivityItem> ActiveItems { get; }
    IslandActivityItem? PrimaryActivity { get; }
    void PublishOrUpdate(IslandActivityItem item);
    bool Dismiss(string id);
    void Clear();
    event EventHandler? ActivitiesChanged;
}
