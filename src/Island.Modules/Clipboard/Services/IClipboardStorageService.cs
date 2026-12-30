using Island.Modules.Clipboard.Models;

namespace Island.Modules.Clipboard.Services;

/// <summary>
/// Optional local SQLite persistence for clipboard entries (disabled by default for privacy).
/// </summary>
public interface IClipboardStorageService
{
    Task<IReadOnlyList<ClipboardEntry>> LoadAsync(int capacity, CancellationToken cancellationToken = default);
    Task UpsertAsync(ClipboardEntry entry, CancellationToken cancellationToken = default);
    Task DeleteAsync(string id, CancellationToken cancellationToken = default);
    Task ClearUnpinnedAsync(CancellationToken cancellationToken = default);
    Task WipeAllAsync(CancellationToken cancellationToken = default);
}
