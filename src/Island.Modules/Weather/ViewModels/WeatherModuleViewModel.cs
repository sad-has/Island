using System.Collections.ObjectModel;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Modules.Weather.Models;
using Island.Modules.Weather.Services;

namespace Island.Modules.Weather.ViewModels;

public sealed record HourlyChipItem(string HourLabel, string TempLabel, string Condition);

public sealed record DailyRowItem(string DayLabel, string Condition, string RangeLabel);

/// <summary>
/// ViewModel for the Weather widget supporting Open-Meteo search, C/F switching, hourly/weekly forecast, and offline states.
/// </summary>
public sealed partial class WeatherModuleViewModel : ObservableObject, IDisposable
{
    private readonly IWeatherService _weatherService;
    private readonly ISettingsService _settingsService;

    [ObservableProperty]
    private string _locationSearchQuery = string.Empty;

    [ObservableProperty]
    private bool _hasSearchResults;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private bool _hasForecast;

    [ObservableProperty]
    private bool _isEmpty = true;

    [ObservableProperty]
    private bool _hasError;

    [ObservableProperty]
    private string _errorMessage = string.Empty;

    [ObservableProperty]
    private bool _isOfflineCached;

    [ObservableProperty]
    private string _locationTitle = string.Empty;

    [ObservableProperty]
    private string _currentTempText = "--";

    [ObservableProperty]
    private string _conditionSummaryText = string.Empty;

    [ObservableProperty]
    private string _detailsText = string.Empty;

    [ObservableProperty]
    private string _sunTimesText = string.Empty;

    [ObservableProperty]
    private bool _useFahrenheit;

    [ObservableProperty]
    private bool _allowAutoLocation;

    public ObservableCollection<GeocodingResult> SearchResults { get; } = [];
    public ObservableCollection<HourlyChipItem> HourlyItems { get; } = [];
    public ObservableCollection<DailyRowItem> DailyItems { get; } = [];

    public WeatherModuleViewModel(IWeatherService weatherService, ISettingsService settingsService)
    {
        _weatherService = weatherService;
        _settingsService = settingsService;
        _weatherService.WeatherUpdated += OnWeatherUpdated;
        _settingsService.SettingsChanged += OnSettingsChanged;

        RenderSnapshot(_weatherService.LatestSnapshot, null);
    }

    [RelayCommand]
    private async Task SearchCityAsync()
    {
        if (string.IsNullOrWhiteSpace(LocationSearchQuery))
        {
            SearchResults.Clear();
            HasSearchResults = false;
            return;
        }

        IsLoading = true;
        HasError = false;
        try
        {
            var found = await _weatherService.SearchLocationsAsync(LocationSearchQuery);
            SearchResults.Clear();
            foreach (var r in found)
            {
                SearchResults.Add(r);
            }

            HasSearchResults = SearchResults.Count > 0;
            if (!HasSearchResults)
            {
                HasError = true;
                ErrorMessage = $"No locations found matching '{LocationSearchQuery.Trim()}'.";
            }
        }
        catch (Exception ex)
        {
            HasError = true;
            ErrorMessage = $"Location search failed: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    [RelayCommand]
    private async Task SelectLocationAsync(GeocodingResult? result)
    {
        if (result is null)
        {
            return;
        }

        SearchResults.Clear();
        HasSearchResults = false;
        LocationSearchQuery = string.Empty;

        var updated = _settingsService.Current.Clone();
        updated.WeatherLocationName = result.DisplayLabel;
        updated.WeatherLatitude = result.Latitude;
        updated.WeatherLongitude = result.Longitude;
        await _settingsService.SaveAsync(updated);

        await FetchForLocationAsync(result.Latitude, result.Longitude, result.DisplayLabel, forceRefresh: true);
    }

    [RelayCommand]
    private async Task RefreshAsync()
    {
        var s = _settingsService.Current;
        if (s.WeatherLatitude is { } lat && s.WeatherLongitude is { } lon && !string.IsNullOrWhiteSpace(s.WeatherLocationName))
        {
            await FetchForLocationAsync(lat, lon, s.WeatherLocationName, forceRefresh: true);
        }
    }

    [RelayCommand]
    private async Task ToggleUnitAsync()
    {
        var updated = _settingsService.Current.Clone();
        updated.WeatherUseFahrenheit = !updated.WeatherUseFahrenheit;
        await _settingsService.SaveAsync(updated);
    }

    [RelayCommand]
    private async Task DetectLocationWithConsentAsync()
    {
        if (!_settingsService.Current.AllowAutomaticLocation)
        {
            var updated = _settingsService.Current.Clone();
            updated.AllowAutomaticLocation = true;
            await _settingsService.SaveAsync(updated);
        }

        IsLoading = true;
        var (loc, err) = await _weatherService.DetectDeviceLocationAsync();
        IsLoading = false;

        if (loc is null)
        {
            HasError = true;
            ErrorMessage = err ?? "Location unavailable.";
            return;
        }

        await SelectLocationAsync(loc);
    }

    private async Task FetchForLocationAsync(double lat, double lon, string name, bool forceRefresh)
    {
        IsLoading = true;
        var result = await _weatherService.GetForecastAsync(lat, lon, name, forceRefresh);
        IsLoading = false;
        RenderSnapshot(result.Snapshot, result.ErrorMessage);
    }

    private void OnWeatherUpdated(object? sender, EventArgs e)
    {
        RunOnUi(() => RenderSnapshot(_weatherService.LatestSnapshot, null));
    }

    private void OnSettingsChanged(object? sender, IslandSettings e)
    {
        RunOnUi(() => RenderSnapshot(_weatherService.LatestSnapshot, null));
    }

    private void RenderSnapshot(WeatherSnapshot? snapshot, string? error)
    {
        UseFahrenheit = _settingsService.Current.WeatherUseFahrenheit;
        AllowAutoLocation = _settingsService.Current.AllowAutomaticLocation;

        if (!string.IsNullOrWhiteSpace(error))
        {
            HasError = true;
            ErrorMessage = error;
        }
        else if (snapshot is not null)
        {
            HasError = false;
            ErrorMessage = string.Empty;
        }

        if (snapshot is null)
        {
            HasForecast = false;
            IsEmpty = true;
            return;
        }

        IsEmpty = false;
        HasForecast = true;
        IsOfflineCached = snapshot.IsFromOfflineCache;
        LocationTitle = snapshot.LocationName;
        CurrentTempText = WmoWeatherCodeHelper.FormatTemperatureString(snapshot.TemperatureCelsius, UseFahrenheit);
        ConditionSummaryText = $"{snapshot.ConditionLabel} • Feels like {WmoWeatherCodeHelper.FormatTemperatureString(snapshot.ApparentCelsius, UseFahrenheit)}";
        DetailsText = $"Wind {snapshot.WindSpeedKmh:F0} km/h • Humidity {snapshot.HumidityPercent}%";

        var srText = snapshot.Sunrise?.ToLocalTime().ToString("t") ?? "--";
        var ssText = snapshot.Sunset?.ToLocalTime().ToString("t") ?? "--";
        SunTimesText = $"Sunrise {srText}  •  Sunset {ssText}";

        HourlyItems.Clear();
        foreach (var h in snapshot.Hourly.Take(6))
        {
            HourlyItems.Add(new HourlyChipItem(
                h.Time.ToLocalTime().ToString("HH:mm"),
                WmoWeatherCodeHelper.FormatTemperatureString(h.TemperatureCelsius, UseFahrenheit),
                h.ConditionLabel));
        }

        DailyItems.Clear();
        foreach (var d in snapshot.Daily.Take(7))
        {
            var day = d.Date == DateOnly.FromDateTime(DateTime.Now) ? "Today" : d.Date.ToString("ddd");
            var minStr = WmoWeatherCodeHelper.FormatTemperatureString(d.MinCelsius, UseFahrenheit);
            var maxStr = WmoWeatherCodeHelper.FormatTemperatureString(d.MaxCelsius, UseFahrenheit);
            DailyItems.Add(new DailyRowItem(day, d.ConditionLabel, $"{minStr} / {maxStr}"));
        }
    }

    private static void RunOnUi(Action action)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.CheckAccess())
        {
            action();
            return;
        }

        dispatcher.BeginInvoke(action);
    }

    public void Dispose()
    {
        _weatherService.WeatherUpdated -= OnWeatherUpdated;
        _settingsService.SettingsChanged -= OnSettingsChanged;
    }
}
