using Island.Core.Models;

namespace Island.Themes;

/// <summary>
/// Resolves seasonal and weather-adaptive variants for dark-first climate community theme packs.
/// </summary>
public static class SeasonalClimateThemeFactory
{
    public const string DefaultPackName = "Seasonal Climate";
    public const string CurrentPackVersion = "1.1.0";

    private static ThemePaletteVariant CreateDarkVariant(string label, string key, string borderHex, string accentHex) => new()
    {
        Label = label,
        SeasonKey = key,
        IsDark = true,
        SurfaceColorHex = "#111215",
        CardColorHex = "#1A1C22",
        ChipColorHex = "#22252D",
        BorderColorHex = borderHex,
        TextPrimaryColorHex = "#F4F5F7",
        TextSecondaryColorHex = "#9CA3AF",
        TextMutedColorHex = "#6B7280",
        AccentColorHex = accentHex
    };

    public static ThemeDefinition BuildDefaultPack()
    {
        var winter = CreateDarkVariant("Winter Snowfall", "winter", "#334155", "#7DD3FC");
        var spring = CreateDarkVariant("Spring Verdant Bloom", "spring", "#2D4A3D", "#34D399");
        var summer = CreateDarkVariant("Summer Solstice Sun", "summer", "#483827", "#F59E0B");
        var autumn = CreateDarkVariant("Autumn Maple Harvest", "autumn", "#4C352D", "#EA580C");
        var rainy = CreateDarkVariant("Storm & Rain Mist", "rainy", "#2D425A", "#38BDF8");

        return new ThemeDefinition
        {
            Name = DefaultPackName,
            Author = "ISLAND Community",
            Version = CurrentPackVersion,
            ClimateMode = "auto-season",
            IsDark = true,
            SurfaceColorHex = winter.SurfaceColorHex,
            CardColorHex = winter.CardColorHex,
            ChipColorHex = winter.ChipColorHex,
            BorderColorHex = winter.BorderColorHex,
            TextPrimaryColorHex = winter.TextPrimaryColorHex,
            TextSecondaryColorHex = winter.TextSecondaryColorHex,
            TextMutedColorHex = winter.TextMutedColorHex,
            AccentColorHex = winter.AccentColorHex,
            Seasons = new Dictionary<string, ThemePaletteVariant>(StringComparer.OrdinalIgnoreCase)
            {
                ["winter"] = winter,
                ["spring"] = spring,
                ["summer"] = summer,
                ["autumn"] = autumn,
                ["rainy"] = rainy
            }
        };
    }

    public static ThemeDefinition Resolve(ThemeDefinition definition, ThemeClimateContext? context)
    {
        ArgumentNullException.ThrowIfNull(definition);

        if (definition.Seasons is null ||
            definition.Seasons.Count == 0 ||
            !string.Equals(definition.ClimateMode, "auto-season", StringComparison.OrdinalIgnoreCase))
        {
            return definition;
        }

        var effectiveContext = context ?? new ThemeClimateContext(DateTimeOffset.Now);
        var (seasonKey, reason) = DetermineSeasonKey(effectiveContext);

        if (!TryGetSeasonVariant(definition.Seasons, seasonKey, out var variant) &&
            !TryGetSeasonVariant(definition.Seasons, GetAstronomicalSeason(effectiveContext.LocalTime.Month, effectiveContext.Latitude < 0), out variant))
        {
            variant = definition.Seasons.Values.First();
        }

        return definition.CloneWithVariant(variant!, $"{variant!.Label} ({reason})");
    }

    public static (string SeasonKey, string Reason) DetermineSeasonKey(ThemeClimateContext context)
    {
        if (context.WeatherCode is int code)
        {
            if (IsSnowWeatherCode(code))
            {
                return ("winter", "Live Snow");
            }

            if (IsRainWeatherCode(code))
            {
                return ("rainy", "Live Rain");
            }
        }

        if (context.TemperatureCelsius is <= 2.0)
        {
            return ("winter", "Freezing Climate");
        }

        var isSouthernHemisphere = context.Latitude is < 0;
        var season = GetAstronomicalSeason(context.LocalTime.Month, isSouthernHemisphere);
        var hemiLabel = isSouthernHemisphere ? "Southern Season" : "Current Season";
        return (season, hemiLabel);
    }

    private static string GetAstronomicalSeason(int month, bool southernHemisphere)
    {
        var northern = month switch
        {
            12 or 1 or 2 => "winter",
            3 or 4 or 5 => "spring",
            6 or 7 or 8 => "summer",
            _ => "autumn"
        };

        if (!southernHemisphere)
        {
            return northern;
        }

        return northern switch
        {
            "winter" => "summer",
            "spring" => "autumn",
            "summer" => "winter",
            _ => "spring"
        };
    }

    private static bool IsSnowWeatherCode(int code) => code is 71 or 73 or 75 or 77 or 85 or 86;

    private static bool IsRainWeatherCode(int code) =>
        code is 51 or 53 or 55 or 56 or 57 or 61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 or 95 or 96 or 99;

    private static bool TryGetSeasonVariant(
        Dictionary<string, ThemePaletteVariant> map,
        string key,
        out ThemePaletteVariant? variant)
    {
        if (map.TryGetValue(key, out variant))
        {
            return true;
        }

        foreach (var pair in map)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                variant = pair.Value;
                return true;
            }
        }

        variant = null;
        return false;
    }
}
