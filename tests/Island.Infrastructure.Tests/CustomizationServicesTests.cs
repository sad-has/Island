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
