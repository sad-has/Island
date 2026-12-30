using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Core.Modules;
using Island.Modules.Weather.Models;
using Island.Modules.Weather.Services;
using Island.Modules.Weather.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Island.Modules.Weather;

/// <summary>
/// Registers the Open-Meteo Weather module with caching, throttling, and opt-in geolocation.
/// </summary>
public sealed class WeatherModule : IIslandModule, IModulePanelContributor
{
    private IWeatherService? _weatherService;
    private ISettingsService? _settingsService;

    public ModuleDescriptor Descriptor { get; } = new(
        Id: "weather",
        DisplayName: "Weather",
        Description: "Hourly and 7-day forecasts powered by Open-Meteo with local caching and offline resilience",
        Version: "1.0.0",
        DefaultOrder: 20,
        EnabledByDefault: true);

    public ModuleNavigationTab NavigationTab { get; } = new(
        Id: "weather",
        Label: "Weather",
        IconGeometry: "M 6,2 A 4,4 0 1 0 6,10 A 4,4 0 1 0 6,2 Z",
        Order: 20,
        IsModuleBacked: true);

    public Uri ResourceDictionaryUri { get; } =
        new("pack://application:,,,/Island.Modules.Weather;component/Views/WeatherModuleTemplates.xaml", UriKind.Absolute);

    public void RegisterServices(IServiceCollection services)
    {
        services.AddSingleton<OpenMeteoWeatherService>();
        services.AddSingleton<IWeatherService>(sp => sp.GetRequiredService<OpenMeteoWeatherService>());
        services.AddSingleton<IClimateStateProvider>(sp => sp.GetRequiredService<OpenMeteoWeatherService>());
        services.AddTransient<WeatherModuleViewModel>();
        services.AddSingleton<IModulePanelContributor>(this);
    }

    public async Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
    {
        _settingsService = serviceProvider.GetRequiredService<ISettingsService>();
        _weatherService = serviceProvider.GetRequiredService<IWeatherService>();
        // Kick off cache load + non-blocking background refresh so startup never stalls offline.
        await _weatherService.InitializeAsync(cancellationToken).ConfigureAwait(false);
    }

    public Task ShutdownAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public object CreatePanelViewModel(IServiceProvider serviceProvider) =>
        serviceProvider.GetRequiredService<WeatherModuleViewModel>();

    public string? GetOverviewBadge()
    {
        var snap = _weatherService?.LatestSnapshot;
        if (snap is null)
        {
            return "No location";
        }

        var useF = _settingsService?.Current.WeatherUseFahrenheit ?? false;
        return $"{WmoWeatherCodeHelper.FormatTemperatureString(snap.TemperatureCelsius, useF)} • {snap.ConditionLabel}";
    }
}
