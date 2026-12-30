namespace Island.Core.Models;

/// <summary>
/// Represents a curated accent color swatch preset for the theme system.
/// </summary>
public sealed record AccentPreset(string Name, string Hex);

/// <summary>
/// Provides curated default accent presets aligned with ISLAND's restrained visual direction.
/// </summary>
public static class ThemePresets
{
    public static IReadOnlyList<AccentPreset> Accents { get; } =
    [
        new("Slate Cobalt", "#5B8DEF"),
        new("Ice Silver", "#94A3B8"),
        new("Emerald Pine", "#34D399"),
        new("Sky Cyan", "#38BDF8"),
        new("Amber Gold", "#EAB308"),
        new("Coral Rose", "#F87171")
    ];
}
