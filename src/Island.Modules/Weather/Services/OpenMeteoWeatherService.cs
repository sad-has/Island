using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Modules.Weather.Models;
using Microsoft.Extensions.Logging;
using Windows.Devices.Geolocation;

namespace Island.Modules.Weather.Services;

/// <summary>
/// Open-Meteo weather service with local caching, request throttling, offline fallback, and opt-in geolocation.
/// </summary>
public sealed class OpenMeteoWeatherService : IWeatherService, IClimateStateProvider
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan ManualRefreshCooldown = TimeSpan.FromSeconds(15);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly ISettingsService _settingsService;
    private readonly ILogger<OpenMeteoWeatherService> _logger;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly string _cacheFilePath;
    private readonly SemaphoreSlim _fetchGate = new(1, 1);

    private DateTimeOffset _lastForcedAttempt = DateTimeOffset.MinValue;
    private bool _disposed;

    public WeatherSnapshot? LatestSnapshot { get; private set; }

    public event EventHandler? WeatherUpdated;
    public event EventHandler? ClimateChanged;

    public ThemeClimateContext GetCurrentClimate(double? fallbackLatitude = null) => new(
        LocalTime: DateTimeOffset.Now,
        WeatherCode: LatestSnapshot?.WeatherCode,
        TemperatureCelsius: LatestSnapshot?.TemperatureCelsius,
        Latitude: LatestSnapshot?.Latitude ?? fallbackLatitude);

    public OpenMeteoWeatherService(
        ISettingsService settingsService,
        ILogger<OpenMeteoWeatherService> logger,
        HttpClient? httpClient = null,
        string? cacheDirectory = null)
    {
        _settingsService = settingsService;
        _logger = logger;
        _ownsHttpClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        if (!_httpClient.DefaultRequestHeaders.UserAgent.Any())
        {
            _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ISLAND-Desktop/1.0");
        }

        var dir = cacheDirectory ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ISLAND");
        _cacheFilePath = Path.Combine(dir, "weather-cache.json");
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await LoadCacheAsync(cancellationToken).ConfigureAwait(false);

        var settings = _settingsService.Current;
        if (settings.WeatherLatitude is { } lat &&
            settings.WeatherLongitude is { } lon &&
            !string.IsNullOrWhiteSpace(settings.WeatherLocationName))
        {
            var isFresh = LatestSnapshot is not null &&
                          Math.Abs(LatestSnapshot.Latitude - lat) < 0.01 &&
                          Math.Abs(LatestSnapshot.Longitude - lon) < 0.01 &&
                          DateTimeOffset.UtcNow - LatestSnapshot.FetchedAt < CacheTtl;

            if (!isFresh)
            {
                _ = Task.Run(async () =>
                {
                    try
                    {
                        await GetForecastAsync(lat, lon, settings.WeatherLocationName, forceRefresh: false, CancellationToken.None)
                            .ConfigureAwait(false);
                    }
                    catch
                    {
                        // Background startup refresh failures surface gracefully via offline cache.
                    }
                });
            }
        }
    }

    public async Task<IReadOnlyList<GeocodingResult>> SearchLocationsAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
        {
            return [];
        }

        var url = $"https://geocoding-api.open-meteo.com/v1/search?name={Uri.EscapeDataString(query.Trim())}&count=6&language=en&format=json";
        using var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

        if (!doc.RootElement.TryGetProperty("results", out var results) || results.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var list = new List<GeocodingResult>();
        foreach (var item in results.EnumerateArray())
        {
            var name = item.TryGetProperty("name", out var n) ? n.GetString() ?? string.Empty : string.Empty;
            if (string.IsNullOrWhiteSpace(name))
            {
                continue;
            }

            var admin1 = item.TryGetProperty("admin1", out var a) ? a.GetString() : null;
            var country = item.TryGetProperty("country", out var c) ? c.GetString() : null;
            var lat = item.TryGetProperty("latitude", out var la) ? la.GetDouble() : 0;
            var lon = item.TryGetProperty("longitude", out var lo) ? lo.GetDouble() : 0;
            list.Add(new GeocodingResult(name, admin1, country, lat, lon));
        }

        return list;
    }

    public async Task<WeatherFetchResult> GetForecastAsync(
        double latitude,
        double longitude,
        string locationName,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        await _fetchGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = DateTimeOffset.UtcNow;

            if (LatestSnapshot is not null &&
                Math.Abs(LatestSnapshot.Latitude - latitude) < 0.01 &&
                Math.Abs(LatestSnapshot.Longitude - longitude) < 0.01)
            {
                if (!forceRefresh && now - LatestSnapshot.FetchedAt < CacheTtl)
                {
                    return new WeatherFetchResult(LatestSnapshot, null);
                }

                if (forceRefresh && now - _lastForcedAttempt < ManualRefreshCooldown)
                {
                    return new WeatherFetchResult(LatestSnapshot, null);
                }
            }

            if (forceRefresh)
            {
                _lastForcedAttempt = now;
            }

            var latStr = latitude.ToString(CultureInfo.InvariantCulture);
            var lonStr = longitude.ToString(CultureInfo.InvariantCulture);
            var url = $"https://api.open-meteo.com/v1/forecast?latitude={latStr}&longitude={lonStr}" +
                      "&current=temperature_2m,apparent_temperature,relative_humidity_2m,weather_code,wind_speed_10m" +
                      "&hourly=temperature_2m,weather_code" +
                      "&daily=weather_code,temperature_2m_max,temperature_2m_min,sunrise,sunset" +
                      "&timezone=auto&forecast_days=7";

            using var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();

            await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);

            var snapshot = ParseOpenMeteoResponse(doc.RootElement, latitude, longitude, locationName);
            LatestSnapshot = snapshot;
            await SaveCacheAsync(snapshot, cancellationToken).ConfigureAwait(false);
            WeatherUpdated?.Invoke(this, EventArgs.Empty);
            ClimateChanged?.Invoke(this, EventArgs.Empty);
            return new WeatherFetchResult(snapshot, null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Weather fetch failed for {Location}.", locationName);
            if (LatestSnapshot is not null)
            {
                LatestSnapshot.IsFromOfflineCache = true;
                WeatherUpdated?.Invoke(this, EventArgs.Empty);
                return new WeatherFetchResult(LatestSnapshot, $"Offline: showing cached forecast ({ex.Message})", IsOfflineFallback: true);
            }

            return new WeatherFetchResult(null, $"Unable to fetch weather: {ex.Message}");
        }
        finally
        {
            _fetchGate.Release();
        }
    }

    public async Task<(GeocodingResult? Location, string? ErrorMessage)> DetectDeviceLocationAsync(CancellationToken cancellationToken = default)
    {
        if (!_settingsService.Current.AllowAutomaticLocation)
        {
            return (null, "Automatic location access is disabled. Enable permission or select a city manually.");
        }

        try
        {
            var access = await Geolocator.RequestAccessAsync().AsTask(cancellationToken).ConfigureAwait(false);
            if (access != GeolocationAccessStatus.Allowed)
            {
                return (null, "Windows location permission was denied. Enable Location in Windows Settings or enter a city manually.");
            }

            var geolocator = new Geolocator { DesiredAccuracyInMeters = 5000 };
            var pos = await geolocator.GetGeopositionAsync().AsTask(cancellationToken).ConfigureAwait(false);
            var lat = pos.Coordinate.Point.Position.Latitude;
            var lon = pos.Coordinate.Point.Position.Longitude;

            return (new GeocodingResult(
                Name: $"Current Location ({lat:F2}, {lon:F2})",
                Admin1: null,
                Country: null,
                Latitude: lat,
                Longitude: lon), null);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Geolocation detection failed.");
            return (null, $"Location detection unavailable: {ex.Message}");
        }
    }

    private static WeatherSnapshot ParseOpenMeteoResponse(JsonElement root, double lat, double lon, string locationName)
    {
        var current = root.GetProperty("current");
        var temp = current.GetProperty("temperature_2m").GetDouble();
        var apparent = current.TryGetProperty("apparent_temperature", out var appEl) ? appEl.GetDouble() : temp;
        var humidity = current.TryGetProperty("relative_humidity_2m", out var humEl) ? humEl.GetInt32() : 0;
        var code = current.TryGetProperty("weather_code", out var codeEl) ? codeEl.GetInt32() : 0;
        var wind = current.TryGetProperty("wind_speed_10m", out var windEl) ? windEl.GetDouble() : 0;

        var hourlyList = new List<HourlyForecastPoint>();
        if (root.TryGetProperty("hourly", out var hourlyEl))
        {
            var times = hourlyEl.GetProperty("time").EnumerateArray().Select(x => x.GetString()).ToArray();
            var temps = hourlyEl.GetProperty("temperature_2m").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            var codes = hourlyEl.GetProperty("weather_code").EnumerateArray().Select(x => x.GetInt32()).ToArray();

            var nowLocal = DateTimeOffset.Now;
            for (var i = 0; i < Math.Min(times.Length, Math.Min(temps.Length, codes.Length)); i++)
            {
                if (!DateTimeOffset.TryParse(times[i], CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt))
                {
                    continue;
                }

                if (dt >= nowLocal.AddHours(-1) && hourlyList.Count < 12)
                {
                    hourlyList.Add(new HourlyForecastPoint(dt, temps[i], codes[i], WmoWeatherCodeHelper.Describe(codes[i])));
                }
            }
        }

        var dailyList = new List<DailyForecastPoint>();
        DateTimeOffset? todaySunrise = null;
        DateTimeOffset? todaySunset = null;

        if (root.TryGetProperty("daily", out var dailyEl))
        {
            var dates = dailyEl.GetProperty("time").EnumerateArray().Select(x => x.GetString()).ToArray();
            var codes = dailyEl.GetProperty("weather_code").EnumerateArray().Select(x => x.GetInt32()).ToArray();
            var mins = dailyEl.GetProperty("temperature_2m_min").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            var maxs = dailyEl.GetProperty("temperature_2m_max").EnumerateArray().Select(x => x.GetDouble()).ToArray();
            var sunrises = dailyEl.TryGetProperty("sunrise", out var srEl)
                ? srEl.EnumerateArray().Select(x => x.GetString()).ToArray()
                : [];
            var sunsets = dailyEl.TryGetProperty("sunset", out var ssEl)
                ? ssEl.EnumerateArray().Select(x => x.GetString()).ToArray()
                : [];

            var count = Math.Min(dates.Length, Math.Min(codes.Length, Math.Min(mins.Length, maxs.Length)));
            for (var i = 0; i < count; i++)
            {
                if (!DateOnly.TryParse(dates[i], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    continue;
                }

                DateTimeOffset? sr = i < sunrises.Length && DateTimeOffset.TryParse(sunrises[i], CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var srParsed) ? srParsed : null;
                DateTimeOffset? ss = i < sunsets.Length && DateTimeOffset.TryParse(sunsets[i], CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var ssParsed) ? ssParsed : null;

                if (i == 0)
                {
                    todaySunrise = sr;
                    todaySunset = ss;
                }

                dailyList.Add(new DailyForecastPoint(date, mins[i], maxs[i], codes[i], WmoWeatherCodeHelper.Describe(codes[i]), sr, ss));
            }
        }

        return new WeatherSnapshot
        {
            LocationName = locationName,
            Latitude = lat,
            Longitude = lon,
            TemperatureCelsius = temp,
            ApparentCelsius = apparent,
            WindSpeedKmh = wind,
            HumidityPercent = humidity,
            WeatherCode = code,
            ConditionLabel = WmoWeatherCodeHelper.Describe(code),
            Sunrise = todaySunrise,
            Sunset = todaySunset,
            FetchedAt = DateTimeOffset.UtcNow,
            Hourly = hourlyList,
            Daily = dailyList,
            IsFromOfflineCache = false
        };
    }

    private async Task LoadCacheAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (!File.Exists(_cacheFilePath))
            {
                return;
            }

            await using var stream = File.OpenRead(_cacheFilePath);
            LatestSnapshot = await JsonSerializer.DeserializeAsync<WeatherSnapshot>(stream, JsonOptions, cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not load weather cache.");
        }
    }

    private async Task SaveCacheAsync(WeatherSnapshot snapshot, CancellationToken cancellationToken)
    {
        try
        {
            var dir = Path.GetDirectoryName(_cacheFilePath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var temp = $"{_cacheFilePath}.{Guid.NewGuid():N}.tmp";
            await using (var fs = File.Create(temp))
            {
                await JsonSerializer.SerializeAsync(fs, snapshot, JsonOptions, cancellationToken).ConfigureAwait(false);
            }

            File.Move(temp, _cacheFilePath, overwrite: true);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Could not save weather cache.");
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }

        _fetchGate.Dispose();
    }
}
