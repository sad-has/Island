using Island.Modules.Clipboard.Models;

namespace Island.Modules.Clipboard.Services;

/// <summary>
/// Manages clipboard change monitoring, history retention, pinning, and privacy filtering.
/// </summary>
public interface IClipboardHistoryService : IDisposable
{
    IReadOnlyList<ClipboardEntry> Entries { get; }
    bool IsPaused { get; }
    bool IsPersistenceEnabled { get; }
    string? LastError { get; }

    Task InitializeAsync(CancellationToken cancellationToken = default);
    void StopListening();
    Task CopyToClipboardAsync(ClipboardEntry entry);
    Task TogglePinAsync(string id);
    Task DeleteAsync(string id);
    Task ClearUnpinnedAsync();
    Task SetPausedAsync(bool paused);
    Task SetPersistenceEnabledAsync(bool enabled);

    event EventHandler? HistoryChanged;
}
