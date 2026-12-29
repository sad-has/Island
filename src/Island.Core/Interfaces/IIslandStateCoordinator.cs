using Island.Core.Enums;

namespace Island.Core.Interfaces;

/// <summary>
/// Controls transitions between Collapsed, CompactActivity, and Expanded island states.
/// </summary>
public interface IIslandStateCoordinator
{
    IslandVisualState CurrentState { get; }
    bool IsPinned { get; set; }
    bool LastExpandCausedByHover { get; }

    void Expand(bool causedByHover = false);
    void Collapse(bool force = false);
    void ToggleExpanded();
    void NotifyActivityPresenceChanged(bool hasActiveActivity);

    event EventHandler<IslandVisualState>? StateChanged;
    event EventHandler<bool>? PinChanged;
}
