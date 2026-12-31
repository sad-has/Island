using Island.Core.Models;
using Island.Infrastructure.Startup;
using Island.Themes;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Win32;
using Xunit;

namespace Island.Infrastructure.Tests;

public sealed class CustomizationServicesTests : IDisposable
{
    private readonly string _testRegistrySubKey = $@"Software\ISLAND_UnitTest_{Guid.NewGuid():N}";
    private readonly string _tempThemeDir = Path.Combine(Path.GetTempPath(), $"IslandThemesTest_{Guid.NewGuid():N}");

    [Fact]
    public void StartMenuShortcutService_CreatesAndRemovesShortcutInCustomPath()
    {
        Directory.CreateDirectory(_tempThemeDir);
        var shortcutPath = Path.Combine(_tempThemeDir, "StartMenu", "ISLAND.lnk");
        var dummyExe = Path.Combine(_tempThemeDir, "ISLAND.exe");
        File.WriteAllText(dummyExe, "placeholder");

        var service = new StartMenuShortcutService(
            NullLogger<StartMenuShortcutService>.Instance,
            shortcutPath: shortcutPath,
            targetPathResolver: () => dummyExe);

        Assert.False(service.IsEnabled);

        var (createOk, createErr) = service.SetEnabled(true);
        Assert.True(createOk, createErr);
        Assert.True(service.IsEnabled);
        Assert.True(File.Exists(shortcutPath));
        Assert.True(new FileInfo(shortcutPath).Length > 0);

        var (removeOk, removeErr) = service.SetEnabled(false);
        Assert.True(removeOk, removeErr);
        Assert.False(service.IsEnabled);
        Assert.False(File.Exists(shortcutPath));
    }

    [Fact]
    public void RegistryStartupService_TogglesCustomSubKeySafely()
    {
        var service = new RegistryStartupService(NullLogger<RegistryStartupService>.Instance, _testRegistrySubKey);
        Assert.False(service.IsEnabled);

        var (enableOk, enableError) = service.SetEnabled(true);
        Assert.True(enableOk, enableError);
        Assert.True(service.IsEnabled);

        var (disableOk, disableError) = service.SetEnabled(false);
        Assert.True(disableOk, disableError);
        Assert.False(service.IsEnabled);
    }

    [Fact]
    public async Task CommunityThemeService_ExportsListsFindsAndImportsThemes()
    {
        var service = new CommunityThemeService(_tempThemeDir);
        Assert.Empty(service.GetAvailableThemes());

        var theme = new ThemeDefinition
        {
            Name = "Nordic Frost",
            Author = "Test Suite",
            Version = "1.0.0",
            IsDark = true,
            AccentColorHex = "#62B6CB",
            SurfaceColorHex = "#161B22"
        };

        var exportedPath = await service.ExportThemeAsync(theme);
        Assert.True(File.Exists(exportedPath));

        // Ensure malformed JSON does not break enumeration
        await File.WriteAllTextAsync(Path.Combine(_tempThemeDir, "broken.json"), "{ invalid json");

        var loadedList = service.GetAvailableThemes();
        Assert.Single(loadedList);
        Assert.Equal("Nordic Frost", loadedList[0].Name);

        var found = service.FindByName("nordic frost");
        Assert.NotNull(found);
        Assert.Equal("#62B6CB", found.AccentColorHex);

        // Import from external path with empty theme name -> falls back to file stem
        var importSource = Path.Combine(_tempThemeDir, "external.tmp");
        await File.WriteAllTextAsync(importSource, """{"name":"","accentColorHex":"#4C9A7A","isDark":false}""");
        var importDir2 = Path.Combine(_tempThemeDir, "imported");
        var service2 = new CommunityThemeService(importDir2);
        var imported = await service2.ImportThemeAsync(importSource);
        Assert.Equal("external", imported.Name);
        Assert.False(imported.IsDark);
        Assert.Single(service2.GetAvailableThemes());
    }

    [Fact]
    public void SeasonalClimatePack_AdaptsToSeasonsWeatherAndHemisphere()
    {
        var dir = Path.Combine(_tempThemeDir, "seasonal");
        var service = new CommunityThemeService(dir);
        service.EnsureDefaultCommunityPacks();

        var decNorth = service.ResolveTheme(SeasonalClimateThemeFactory.DefaultPackName,
            new ThemeClimateContext(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero), Latitude: 51.5));
        Assert.NotNull(decNorth);
        Assert.Equal("winter", decNorth.ActiveSeasonKey);
        Assert.True(decNorth.IsDark);
        Assert.Equal("#111215", decNorth.SurfaceColorHex);

        var aprNorth = service.ResolveTheme(SeasonalClimateThemeFactory.DefaultPackName,
            new ThemeClimateContext(new DateTimeOffset(2026, 4, 15, 12, 0, 0, TimeSpan.Zero), TemperatureCelsius: 18.0, Latitude: 51.5));
        Assert.NotNull(aprNorth);
        Assert.Equal("spring", aprNorth.ActiveSeasonKey);

        var julNorth = service.ResolveTheme(SeasonalClimateThemeFactory.DefaultPackName,
            new ThemeClimateContext(new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero), TemperatureCelsius: 28.0, Latitude: 51.5));
        Assert.NotNull(julNorth);
        Assert.Equal("summer", julNorth.ActiveSeasonKey);

        var octNorth = service.ResolveTheme(SeasonalClimateThemeFactory.DefaultPackName,
            new ThemeClimateContext(new DateTimeOffset(2026, 10, 15, 12, 0, 0, TimeSpan.Zero), TemperatureCelsius: 14.0, Latitude: 51.5));
        Assert.NotNull(octNorth);
        Assert.Equal("autumn", octNorth.ActiveSeasonKey);

        var julySnowOverride = service.ResolveTheme(SeasonalClimateThemeFactory.DefaultPackName,
            new ThemeClimateContext(new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero), WeatherCode: 73, TemperatureCelsius: -2.0, Latitude: 51.5));
        Assert.NotNull(julySnowOverride);
        Assert.Equal("winter", julySnowOverride.ActiveSeasonKey);

        var rainOverride = service.ResolveTheme(SeasonalClimateThemeFactory.DefaultPackName,
            new ThemeClimateContext(new DateTimeOffset(2026, 7, 15, 12, 0, 0, TimeSpan.Zero), WeatherCode: 61, TemperatureCelsius: 19.0, Latitude: 51.5));
        Assert.NotNull(rainOverride);
        Assert.Equal("rainy", rainOverride.ActiveSeasonKey);

        var decSydney = service.ResolveTheme(SeasonalClimateThemeFactory.DefaultPackName,
            new ThemeClimateContext(new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero), TemperatureCelsius: 26.0, Latitude: -33.86));
        Assert.NotNull(decSydney);
        Assert.Equal("summer", decSydney.ActiveSeasonKey);
    }

    [Fact]
    public void CommunityThemeService_EnsuresDefaultMaterialPacksInThemesFolder()
    {
        var dir = Path.Combine(_tempThemeDir, "defaults");
        var service = new CommunityThemeService(dir);
        service.EnsureDefaultCommunityPacks();

        var available = service.GetAvailableThemes();
        Assert.Contains(available, t => t.Name == "Seasonal Climate");
        Assert.Contains(available, t => t.Name == "Glassmorphism" && t.BaseTheme == "Glassmorphism" && t.IsDark);
        Assert.Contains(available, t => t.Name == "Neumorphism" && t.BaseTheme == "Neumorphism" && !t.IsDark);
        Assert.Contains(available, t => t.Name == "Claymorphism" && t.BaseTheme == "Claymorphism" && !t.IsDark);

        Assert.True(File.Exists(Path.Combine(dir, "Glassmorphism.json")));
        Assert.True(File.Exists(Path.Combine(dir, "Neumorphism.json")));
        Assert.True(File.Exists(Path.Combine(dir, "Claymorphism.json")));
        Assert.True(File.Exists(Path.Combine(dir, "Seasonal Climate.json")));
    }

    [Fact]
    public void ThemeService_IdentifiesDarkSurfaceThemesCorrectly()
    {
        Assert.True(ThemeService.IsDarkThemeMode(Island.Core.Enums.IslandThemeMode.Dark));
        Assert.True(ThemeService.IsDarkThemeMode(Island.Core.Enums.IslandThemeMode.Glassmorphism));
        Assert.False(ThemeService.IsDarkThemeMode(Island.Core.Enums.IslandThemeMode.Light));
        Assert.False(ThemeService.IsDarkThemeMode(Island.Core.Enums.IslandThemeMode.Neumorphism));
        Assert.False(ThemeService.IsDarkThemeMode(Island.Core.Enums.IslandThemeMode.Claymorphism));
    }

    public void Dispose()
    {
        try
        {
            Registry.CurrentUser.DeleteSubKeyTree(_testRegistrySubKey, throwOnMissingSubKey: false);
        }
        catch
        {
            // Best-effort registry cleanup
        }

        if (Directory.Exists(_tempThemeDir))
        {
            try
            {
                Directory.Delete(_tempThemeDir, recursive: true);
            }
            catch
            {
                // Best-effort temp cleanup
            }
        }
    }
}
