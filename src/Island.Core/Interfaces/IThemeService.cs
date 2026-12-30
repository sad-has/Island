using Island.Core.Enums;

namespace Island.Core.Interfaces;

/// <summary>
/// Applies theme palettes, accent colors, and surface opacity across the UI.
/// </summary>
public interface IThemeService
{
    IslandThemeMode CurrentTheme { get; }
    void ApplyTheme(IslandThemeMode theme, string accentColorHex, double backgroundOpacity, double fontScale = 1.0);
    bool IsValidHexColor(string? hex);
}
