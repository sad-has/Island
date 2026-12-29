namespace Island.Core.Models;

/// <summary>
/// Represents an active contextual event surfaced in the Focus / Activity state.
/// </summary>
public sealed record IslandActivityItem(
    string Id,
    string SourceModuleId,
    string Title,
    string? Subtitle = null,
    string? AccentColorHex = null,
    int Priority = 0,
    TimeSpan? Duration = null)
{
    public DateTimeOffset CreatedAt { get; init; } = DateTimeOffset.UtcNow;
}
