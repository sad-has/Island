namespace Island.Core.Models;

/// <summary>
/// Represents a notification card surfaced in the Notifications module and Focus pill.
/// </summary>
public sealed record AppNotificationItem(
    string Id,
    string AppName,
    string Title,
    string Message,
    DateTimeOffset Timestamp,
    string? SourceModuleId = null,
    string? DeduplicationKey = null)
{
    public string LocalTimeLabel => Timestamp.ToLocalTime().ToString("t");
}
