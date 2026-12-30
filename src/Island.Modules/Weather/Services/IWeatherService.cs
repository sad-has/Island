using Island.Modules.Weather.Models;

namespace Island.Modules.Weather.Services;

public sealed record WeatherFetchResult(
    WeatherSnapshot? Snapshot,
    string? ErrorMessage,
    bool IsOfflineFallback = false);

/// <summary>
/// Provides geocoding, cached Open-Meteo weather forecasts, and opt-in device geolocation.
/// </summary>
public interface IWeatherService : IDisposable
{
    WeatherSnapshot? LatestSnapshot { get; }
    Task InitializeAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<GeocodingResult>> SearchLocationsAsync(string query, CancellationToken cancellationToken = default);
    Task<WeatherFetchResult> GetForecastAsync(double latitude, double longitude, string locationName, bool forceRefresh = false, CancellationToken cancellationToken = default);
    Task<(GeocodingResult? Location, string? ErrorMessage)> DetectDeviceLocationAsync(CancellationToken cancellationToken = default);
    event EventHandler? WeatherUpdated;
}
