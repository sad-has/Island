using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Loads, saves, and resets persistent local application configuration.
/// </summary>
public interface ISettingsService
{
    IslandSettings Current { get; }
    Task<IslandSettings> LoadAsync(CancellationToken cancellationToken = default);
    Task SaveAsync(IslandSettings settings, CancellationToken cancellationToken = default);
    Task<IslandSettings> ResetToDefaultsAsync(CancellationToken cancellationToken = default);
    event EventHandler<IslandSettings>? SettingsChanged;
}
