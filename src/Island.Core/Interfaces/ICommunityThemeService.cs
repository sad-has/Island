using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Discovers, validates, imports, exports, and resolves community JSON themes.
/// </summary>
public interface ICommunityThemeService
{
    string ThemesDirectory { get; }
    void EnsureDefaultCommunityPacks();
    IReadOnlyList<ThemeDefinition> GetAvailableThemes();
    ThemeDefinition? FindByName(string? name);
    ThemeDefinition? ResolveTheme(string? name, ThemeClimateContext? climateContext = null);
    Task<ThemeDefinition> ImportThemeAsync(string filePath, CancellationToken cancellationToken = default);
    Task<string> ExportThemeAsync(ThemeDefinition theme, CancellationToken cancellationToken = default);
}
