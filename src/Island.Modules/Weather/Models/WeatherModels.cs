namespace Island.Modules.Weather.Models;

public sealed record GeocodingResult(
    string Name,
    string? Admin1,
    string? Country,
    double Latitude,
    double Longitude)
{
    public string DisplayLabel => string.Join(", ",
        new[] { Name, Admin1, Country }.Where(s => !string.IsNullOrWhiteSpace(s)));
}

public sealed record HourlyForecastPoint(
    DateTimeOffset Time,
    double TemperatureCelsius,
    int WeatherCode,
    string ConditionLabel);

public sealed record DailyForecastPoint(
    DateOnly Date,
    double MinCelsius,
    double MaxCelsius,
    int WeatherCode,
    string ConditionLabel,
    DateTimeOffset? Sunrise,
    DateTimeOffset? Sunset);

public sealed class WeatherSnapshot
{
    public string LocationName { get; set; } = string.Empty;
    public double Latitude { get; set; }
    public double Longitude { get; set; }
    public double TemperatureCelsius { get; set; }
    public double ApparentCelsius { get; set; }
    public double WindSpeedKmh { get; set; }
    public int HumidityPercent { get; set; }
    public int WeatherCode { get; set; }
    public string ConditionLabel { get; set; } = string.Empty;
    public DateTimeOffset? Sunrise { get; set; }
    public DateTimeOffset? Sunset { get; set; }
    public DateTimeOffset FetchedAt { get; set; }
    public List<HourlyForecastPoint> Hourly { get; set; } = [];
    public List<DailyForecastPoint> Daily { get; set; } = [];
    public bool IsFromOfflineCache { get; set; }
}

/// <summary>
/// Maps WMO weather interpretation codes from Open-Meteo to readable descriptions and icon paths.
/// </summary>
public static class WmoWeatherCodeHelper
{
    public static string Describe(int code) => code switch
    {
        0 => "Clear Sky",
        1 => "Mainly Clear",
        2 => "Partly Cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        51 or 53 or 55 => "Drizzle",
        56 or 57 => "Freezing Drizzle",
        61 or 63 or 65 => "Rain",
        66 or 67 => "Freezing Rain",
        71 or 73 or 75 or 77 => "Snow",
        80 or 81 or 82 => "Rain Showers",
        85 or 86 => "Snow Showers",
        95 => "Thunderstorm",
        96 or 99 => "Thunderstorm & Hail",
        _ => "Conditions Unknown"
    };

    public static double FormatTemperature(double celsius, bool useFahrenheit) =>
        useFahrenheit ? (celsius * 9.0 / 5.0) + 32.0 : celsius;

    public static string FormatTemperatureString(double celsius, bool useFahrenheit) =>
        $"{Math.Round(FormatTemperature(celsius, useFahrenheit)):F0}°{(useFahrenheit ? "F" : "C")}";
}
