using Island.Core.Models;

namespace Island.Themes;

/// <summary>
/// Provides built-in JSON theme pack definitions for Glassmorphism, Neumorphism, and Claymorphism
/// so they are available both inside Customization Studio and as editable files in %LocalAppData%\ISLAND\Themes.
/// </summary>
public static class MaterialThemePackFactory
{
    public const string CurrentPackVersion = "1.0.0";

    public static IReadOnlyList<ThemeDefinition> BuildDefaultMaterialPacks() =>
    [
        CreateGlassmorphismPack(),
        CreateNeumorphismPack(),
        CreateClaymorphismPack()
    ];

    public static ThemeDefinition CreateGlassmorphismPack() => new()
    {
        Name = "Glassmorphism",
        Author = "ISLAND Team",
        Version = CurrentPackVersion,
        Description = "Frosted translucent dark glass with specular rims and subtle depth.",
        BaseTheme = "Glassmorphism",
        IsDark = true,
        SurfaceColorHex = "#182234",
        CardColorHex = "#243148",
        ChipColorHex = "#2A3954",
        BorderColorHex = "#58FFFFFF",
        TextPrimaryColorHex = "#F8FAFC",
        TextSecondaryColorHex = "#CBD5E1",
        TextMutedColorHex = "#94A3B8",
        AccentColorHex = "#60A5FA"
    };

    public static ThemeDefinition CreateNeumorphismPack() => new()
    {
        Name = "Neumorphism",
        Author = "ISLAND Team",
        Version = CurrentPackVersion,
        Description = "Soft extruded cool-alabaster stone with directional highlight and shadow rims.",
        BaseTheme = "Neumorphism",
        IsDark = false,
        SurfaceColorHex = "#E4E9F2",
        CardColorHex = "#E4E9F2",
        ChipColorHex = "#E3E8F1",
        BorderColorHex = "#C9D2E0",
        TextPrimaryColorHex = "#1E293B",
        TextSecondaryColorHex = "#475569",
        TextMutedColorHex = "#64748B",
        AccentColorHex = "#4B7BEC"
    };

    public static ThemeDefinition CreateClaymorphismPack() => new()
    {
        Name = "Claymorphism",
        Author = "ISLAND Team",
        Version = CurrentPackVersion,
        Description = "Sculpted matte pearl clay surfaces with plump corners and inner cushion shine.",
        BaseTheme = "Claymorphism",
        IsDark = false,
        SurfaceColorHex = "#F5F7FC",
        CardColorHex = "#F9FAFE",
        ChipColorHex = "#F4F6FC",
        BorderColorHex = "#CFD8EA",
        TextPrimaryColorHex = "#182032",
        TextSecondaryColorHex = "#4A5670",
        TextMutedColorHex = "#6C7A94",
        AccentColorHex = "#5282F2"
    };
}
