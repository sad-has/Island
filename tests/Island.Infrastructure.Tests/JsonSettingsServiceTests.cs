using Island.Core.Enums;
using Island.Core.Models;
using Island.Infrastructure.Display;
using Island.Infrastructure.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Island.Infrastructure.Tests;

public sealed class JsonSettingsServiceTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "IslandTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task LoadSaveReset_PersistsAndRecoversCleanly()
    {
        using var service = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);

        var initial = await service.LoadAsync();
        Assert.True(File.Exists(Path.Combine(_tempDir, "settings.json")));
        Assert.Equal(IslandThemeMode.Dark, initial.Theme);

        initial.Theme = IslandThemeMode.Light;
        initial.ExpandOnHover = false;
        initial.PositionMode = IslandPositionMode.TopRight;
        initial.WidgetDensity = WidgetDensity.Spacious;
        initial.FontScale = 1.15;
        initial.HasCompletedOnboarding = true;
        await service.SaveAsync(initial);

        using var reloadedService = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
        var reloaded = await reloadedService.LoadAsync();
        Assert.Equal(IslandThemeMode.Light, reloaded.Theme);
        Assert.False(reloaded.ExpandOnHover);
        Assert.Equal(IslandPositionMode.TopRight, reloaded.PositionMode);
        Assert.Equal(WidgetDensity.Spacious, reloaded.WidgetDensity);
        Assert.Equal(1.15, reloaded.FontScale, precision: 2);
        Assert.True(reloaded.HasCompletedOnboarding);

        var reset = await reloadedService.ResetToDefaultsAsync();
        Assert.Equal(IslandThemeMode.Dark, reset.Theme);
        Assert.True(reset.ExpandOnHover);
        Assert.Equal(IslandPositionMode.TopCenter, reset.PositionMode);
        Assert.Equal(WidgetDensity.Comfortable, reset.WidgetDensity);
        Assert.Equal(1.0, reset.FontScale, precision: 2);
    }

    [Fact]
    public async Task LoadAsync_WhenJsonCorrupted_FallsBackToDefaults()
    {
        Directory.CreateDirectory(_tempDir);
        await File.WriteAllTextAsync(Path.Combine(_tempDir, "settings.json"), "{ invalid json ");

        using var service = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
        var loaded = await service.LoadAsync();

        Assert.Equal(IslandThemeMode.Dark, loaded.Theme);
        Assert.Equal(216, loaded.CollapsedWidth);
    }

    [Fact]
    public void Win32DisplayService_EnumeratesLiveMonitorsWithValidDpi()
    {
        using var displayService = new Win32DisplayService(NullLogger<Win32DisplayService>.Instance);
        var monitors = displayService.GetMonitors();

        Assert.NotEmpty(monitors);
        Assert.All(monitors, m =>
        {
            Assert.True(m.Bounds.Width > 0);
            Assert.True(m.Bounds.Height > 0);
            Assert.True(m.ScaleFactor >= 1.0);
        });

        var target = displayService.GetTargetMonitor(null);
        Assert.NotNull(target);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { /* Best-effort cleanup */ }
        }
    }
}
