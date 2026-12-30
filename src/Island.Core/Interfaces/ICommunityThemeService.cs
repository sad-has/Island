using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Discovers, validates, imports, and exports community JSON themes.
/// </summary>
public interface ICommunityThemeService
{
    string ThemesDirectory { get; }
    IReadOnlyList<ThemeDefinition> GetAvailableThemes();
    ThemeDefinition? FindByName(string? name);
    Task<ThemeDefinition> ImportThemeAsync(string filePath, CancellationToken cancellationToken = default);
    Task<string> ExportThemeAsync(ThemeDefinition theme, CancellationToken cancellationToken = default);
}
