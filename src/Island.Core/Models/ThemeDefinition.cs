namespace Island.Core.Models;

/// <summary>
/// Serializable theme schema supporting built-in, community-authored, and climate-adaptive color themes.
/// </summary>
public sealed class ThemeDefinition
{
    public string Name { get; set; } = "Default Dark";
    public string Author { get; set; } = "ISLAND";
    public string Version { get; set; } = "1.0.0";
    public string? Description { get; set; }
    public string? BaseTheme { get; set; }
    public bool IsDark { get; set; } = true;
    public string? ClimateMode { get; set; }
    public string? ActiveClimateLabel { get; set; }
    public string? ActiveSeasonKey { get; set; }
    public Dictionary<string, ThemePaletteVariant>? Seasons { get; set; }

    public string SurfaceColorHex { get; set; } = "#111215";
    public string CardColorHex { get; set; } = "#1A1C22";
    public string ChipColorHex { get; set; } = "#22252D";
    public string BorderColorHex { get; set; } = "#2C303A";
    public string TextPrimaryColorHex { get; set; } = "#F4F5F7";
    public string TextSecondaryColorHex { get; set; } = "#9CA3AF";
    public string TextMutedColorHex { get; set; } = "#6B7280";
    public string AccentColorHex { get; set; } = "#5B8DEF";

    public ThemeDefinition CloneWithVariant(ThemePaletteVariant variant, string resolvedLabel) => new()
    {
        Name = Name,
        Author = Author,
        Version = Version,
        Description = Description,
        BaseTheme = BaseTheme,
        ClimateMode = ClimateMode,
        ActiveClimateLabel = resolvedLabel,
        ActiveSeasonKey = variant.SeasonKey,
        IsDark = variant.IsDark,
        SurfaceColorHex = variant.SurfaceColorHex,
        CardColorHex = variant.CardColorHex,
        ChipColorHex = variant.ChipColorHex,
        BorderColorHex = variant.BorderColorHex,
        TextPrimaryColorHex = variant.TextPrimaryColorHex,
        TextSecondaryColorHex = variant.TextSecondaryColorHex,
        TextMutedColorHex = variant.TextMutedColorHex,
        AccentColorHex = variant.AccentColorHex
    };
}

/// <summary>
/// Per-season or weather condition color palette inside a climate-adaptive community theme pack.
/// </summary>
public sealed class ThemePaletteVariant
{
    public string Label { get; set; } = string.Empty;
    public string SeasonKey { get; set; } = string.Empty;
    public bool IsDark { get; set; } = true;
    public string SurfaceColorHex { get; set; } = "#111215";
    public string CardColorHex { get; set; } = "#1A1C22";
    public string ChipColorHex { get; set; } = "#22252D";
    public string BorderColorHex { get; set; } = "#2C303A";
    public string TextPrimaryColorHex { get; set; } = "#F4F5F7";
    public string TextSecondaryColorHex { get; set; } = "#9CA3AF";
    public string TextMutedColorHex { get; set; } = "#6B7280";
    public string AccentColorHex { get; set; } = "#5B8DEF";
}

/// <summary>
/// Snapshot of date, optional local weather condition, and hemisphere for climate-adaptive theme selection.
/// </summary>
public sealed record ThemeClimateContext(
    DateTimeOffset LocalTime,
    int? WeatherCode = null,
    double? TemperatureCelsius = null,
    double? Latitude = null);
