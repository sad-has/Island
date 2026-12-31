using Island.Core.Enums;
using Island.Core.Models;

namespace Island.Core.Interfaces;

/// <summary>
/// Applies theme palettes, accent colors, community themes, typography, icon sizing, and surface opacity.
/// </summary>
public interface IThemeService
{
    IslandThemeMode CurrentTheme { get; }
    bool IsDarkSurface { get; }
    string? ActiveClimateLabel { get; }
    string? ActiveSeasonKey { get; }

    void ApplyTheme(
        IslandThemeMode theme,
        string accentColorHex,
        double backgroundOpacity,
        double fontScale = 1.0,
        double iconSize = 16.0,
        string? fontFamilyName = null,
        ThemeDefinition? communityTheme = null);
    bool IsValidHexColor(string? hex);
}
