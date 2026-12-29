namespace Island.Core.Enums;

/// <summary>
/// Represents the visual presentation state of the floating island.
/// </summary>
public enum IslandVisualState
{
    /// <summary>
    /// Minimal top-centered floating pill.
    /// </summary>
    Collapsed = 0,

    /// <summary>
    /// Slightly widened pill displaying a live activity or temporary notification.
    /// </summary>
    CompactActivity = 1,

    /// <summary>
    /// Full interactive floating control center.
    /// </summary>
    Expanded = 2
}
