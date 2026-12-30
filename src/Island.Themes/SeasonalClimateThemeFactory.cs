using Island.Core.Models;

namespace Island.Themes;

/// <summary>
/// Resolves seasonal and weather-adaptive variants for climate community theme packs.
/// </summary>
public static class SeasonalClimateThemeFactory
{
    public const string DefaultPackName = "Seasonal Climate";

    public static ThemeDefinition BuildDefaultPack()
    {
        var winter = new ThemePaletteVariant
        {
            Label = "Winter Snowfall",
            SeasonKey = "winter",
            IsDark = false,
            SurfaceColorHex = "#EBF3FC",
            CardColorHex = "#F7FBFF",
            ChipColorHex = "#DCEAF8",
            BorderColorHex = "#B7CDE3",
            TextPrimaryColorHex = "#0F1E30",
            TextSecondaryColorHex = "#3A526B",
            TextMutedColorHex = "#627B94",
            AccentColorHex = "#2563EB"
        };

        var spring = new ThemePaletteVariant
        {
            Label = "Spring Verdant Bloom",
            SeasonKey = "spring",
            IsDark = true,
            SurfaceColorHex = "#0E1713",
            CardColorHex = "#15231D",
            ChipColorHex = "#1D2F27",
            BorderColorHex = "#2D4A3D",
            TextPrimaryColorHex = "#EEF7F2",
            TextSecondaryColorHex = "#9EC2B0",
            TextMutedColorHex = "#6A907D",
            AccentColorHex = "#34D399"
        };

        var summer = new ThemePaletteVariant
        {
            Label = "Summer Solstice Sun",
            SeasonKey = "summer",
            IsDark = true,
            SurfaceColorHex = "#18130E",
            CardColorHex = "#221B14",
            ChipColorHex = "#2E251A",
            BorderColorHex = "#483827",
            TextPrimaryColorHex = "#FAF6F0",
            TextSecondaryColorHex = "#CBBAA4",
            TextMutedColorHex = "#907F6B",
            AccentColorHex = "#F59E0B"
        };

        var autumn = new ThemePaletteVariant
        {
            Label = "Autumn Maple Harvest",
            SeasonKey = "autumn",
            IsDark = true,
            SurfaceColorHex = "#191210",
            CardColorHex = "#241A16",
            ChipColorHex = "#31231E",
            BorderColorHex = "#4D352D",
            TextPrimaryColorHex = "#FAF3EF",
            TextSecondaryColorHex = "#CAB2A7",
            TextMutedColorHex = "#90776D",
            AccentColorHex = "#EA580C"
        };

        var rainy = new ThemePaletteVariant
        {
            Label = "Storm & Rain Mist",
            SeasonKey = "rainy",
            IsDark = true,
            SurfaceColorHex = "#0D141D",
            CardColorHex = "#141E2B",
            ChipColorHex = "#1C293A",
            BorderColorHex = "#2D425A",
            TextPrimaryColorHex = "#EAF3FC",
            TextSecondaryColorHex = "#9BB3CC",
            TextMutedColorHex = "#68819C",
            AccentColorHex = "#38BDF8"
        };

        return new ThemeDefinition
        {
            Name = DefaultPackName,
            Author = "ISLAND Community",
            Version = "1.0.0",
            ClimateMode = "auto-season",
            IsDark = winter.IsDark,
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
