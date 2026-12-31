using System.Windows;
using System.Windows.Threading;
using Island.App.Services;
using Island.Core.Interfaces;
using Island.Core.Modules;
using Island.Core.Services;
using Island.Infrastructure.Audio;
using Island.Infrastructure.Display;
using Island.Infrastructure.Hotkeys;
using Island.Infrastructure.Media;
using Island.Infrastructure.Settings;
using Island.Infrastructure.Startup;
using Island.Infrastructure.Tray;
using Island.Infrastructure.Updates;
using Island.Infrastructure.Windowing;
using Island.Modules.Clipboard;
using Island.Modules.Notifications;
using Island.Modules.QuickActions;
using Island.Modules.SystemMonitor;
using Island.Modules.Weather;
using Island.Themes;
using Island.UI.ViewModels;
using Island.UI.Views;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Island.App;

/// <summary>
/// Application composition root managing dependency injection, single-instance locking, and graceful lifecycle.
/// </summary>
public partial class App : Application
{
    private const string SingleInstanceMutexName = @"Local\ISLAND_DynamicIsland_SingleInstance_Mutex";

    private Mutex? _singleInstanceMutex;
    private ServiceProvider? _serviceProvider;
    private IslandWindow? _mainWindow;
    private ILogger<App>? _logger;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(initiallyOwned: true, SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            Shutdown(0);
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;

        try
        {
            var services = new ServiceCollection();
            ConfigureServices(services);
            _serviceProvider = services.BuildServiceProvider();
            _logger = _serviceProvider.GetRequiredService<ILogger<App>>();

            var settingsService = _serviceProvider.GetRequiredService<ISettingsService>();
            var loadedSettings = await settingsService.LoadAsync();

            var communityThemeService = _serviceProvider.GetRequiredService<ICommunityThemeService>();
            communityThemeService.EnsureDefaultCommunityPacks();

            if (loadedSettings.ShowInStartMenu)
            {
                _serviceProvider.GetRequiredService<IStartMenuShortcutService>().SetEnabled(true);
            }

            var climateProvider = _serviceProvider.GetService<IClimateStateProvider>();
            var climateContext = climateProvider?.GetCurrentClimate(loadedSettings.WeatherLatitude)
                ?? new Island.Core.Models.ThemeClimateContext(DateTimeOffset.Now, Latitude: loadedSettings.WeatherLatitude);

            var themeService = _serviceProvider.GetRequiredService<IThemeService>();
            themeService.ApplyTheme(
                loadedSettings.Theme,
                loadedSettings.AccentColorHex,
                loadedSettings.BackgroundOpacity,
                loadedSettings.FontScale,
                loadedSettings.IconSize,
                loadedSettings.FontFamilyName,
                communityThemeService.ResolveTheme(loadedSettings.CommunityThemeName, climateContext));

            RegisterModuleDataTemplates(_serviceProvider);

            _mainWindow = _serviceProvider.GetRequiredService<IslandWindow>();
            MainWindow = _mainWindow;
            _mainWindow.Show();

            var moduleRegistry = _serviceProvider.GetRequiredService<IModuleRegistry>();
            await moduleRegistry.InitializeEnabledModulesAsync(
                _serviceProvider,
                loadedSettings.EnabledModuleIds,
                loadedSettings.DisabledModuleIds);

            var windowCoordinator = _serviceProvider.GetRequiredService<IAppWindowCoordinator>();
            var skipOnboarding = e.Args.Contains("--skip-onboarding", StringComparer.OrdinalIgnoreCase);
            if (!loadedSettings.HasCompletedOnboarding && !skipOnboarding)
            {
                windowCoordinator.ShowOnboarding();
            }
            else if (e.Args.Contains("--open-settings", StringComparer.OrdinalIgnoreCase))
            {
                windowCoordinator.ShowSettings("appearance");
            }

            _logger.LogInformation("ISLAND started cleanly.");
        }
        catch (Exception ex)
        {
            _logger?.LogCritical(ex, "Fatal error during ISLAND startup.");
            MessageBox.Show(
                $"ISLAND failed to start:\n{ex.Message}",
                "ISLAND Startup Error",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override async void OnExit(ExitEventArgs e)
    {
        DispatcherUnhandledException -= OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException -= OnDomainUnhandledException;

        try
        {
            _mainWindow?.CloseForShutdown();

            if (_serviceProvider is not null)
            {
                var moduleRegistry = _serviceProvider.GetService<IModuleRegistry>();
                if (moduleRegistry is not null)
                {
                    using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                    await moduleRegistry.ShutdownAllAsync(cts.Token);
                }

                await _serviceProvider.DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            _logger?.LogWarning(ex, "Error during shutdown cleanup.");
        }
        finally
        {
            if (_singleInstanceMutex is not null)
            {
                try { _singleInstanceMutex.ReleaseMutex(); } catch { /* Ignore if not owned */ }
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
            }
        }

        base.OnExit(e);
    }

    private static void RegisterModuleDataTemplates(IServiceProvider serviceProvider)
    {
        var contributors = serviceProvider.GetServices<IModulePanelContributor>();
        foreach (var contributor in contributors)
        {
            if (contributor.ResourceDictionaryUri is { } uri)
            {
                Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
            }
        }
    }

    private static void ConfigureServices(IServiceCollection services)
    {
        services.AddLogging(builder =>
        {
            builder.AddDebug();
            builder.SetMinimumLevel(LogLevel.Information);
        });

        // Core services
        var moduleRegistry = new ModuleRegistry();
        services.AddSingleton<IModuleRegistry>(moduleRegistry);
        services.AddSingleton<IActivityCoordinator, ActivityCoordinator>();
        services.AddSingleton<IIslandStateCoordinator, IslandStateCoordinator>();
        services.AddSingleton<INotificationFeedService, NotificationFeedService>();

        // Register Phase 3 feature modules
        moduleRegistry.Register(new ClipboardModule());
        moduleRegistry.Register(new WeatherModule());
        moduleRegistry.Register(new SystemMonitorModule());
        moduleRegistry.Register(new QuickActionsModule());
        moduleRegistry.Register(new NotificationsModule());
        moduleRegistry.RegisterServices(services);

        // Infrastructure services
        services.AddSingleton<ISettingsService>(sp =>
            new JsonSettingsService(sp.GetRequiredService<ILogger<JsonSettingsService>>()));
        services.AddSingleton<IDisplayService, Win32DisplayService>();
        services.AddSingleton<IWindowInteropService, Win32WindowInteropService>();
        services.AddSingleton<ITrayIconService, Win32TrayIconService>();
        services.AddSingleton<IStartupService>(sp =>
            new RegistryStartupService(sp.GetRequiredService<ILogger<RegistryStartupService>>()));
        services.AddSingleton<IStartMenuShortcutService>(sp =>
            new StartMenuShortcutService(sp.GetRequiredService<ILogger<StartMenuShortcutService>>()));
        services.AddSingleton<IGlobalHotkeyService, Win32GlobalHotkeyService>();
        services.AddSingleton<IAudioActivityService, WasapiAudioMonitorService>();
        services.AddSingleton<IMediaPlaybackService, WindowsMediaPlaybackService>();
        services.AddSingleton<ILyricsService, LrclibLyricsService>();
        services.AddSingleton<IApplicationUpdateService>(sp =>
            new GitHubReleaseUpdateService(
                sp.GetRequiredService<ILogger<GitHubReleaseUpdateService>>(),
                requestShutdown: () => Current?.Dispatcher.BeginInvoke(() => Current.Shutdown())));

        // Themes & Window Coordination
        services.AddSingleton<ICommunityThemeService>(_ => new CommunityThemeService());
        services.AddSingleton<IThemeService, ThemeService>();
        services.AddSingleton<IAppWindowCoordinator, AppWindowCoordinator>();

        // Shell & Secondary Windows
        services.AddSingleton<IslandShellViewModel>();
        services.AddSingleton<IslandWindow>();
        services.AddTransient<SettingsViewModel>();
        services.AddTransient<SettingsWindow>();
        services.AddTransient<OnboardingViewModel>();
        services.AddTransient<OnboardingWindow>();
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.LogError(e.Exception, "Unhandled UI dispatcher exception.");
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            _logger?.LogCritical(ex, "Unhandled AppDomain exception (IsTerminating={IsTerminating}).", e.IsTerminating);
        }
    }
}
