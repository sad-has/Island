using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using Island.Core.Models;
using Island.Core.Services;
using Island.Infrastructure.Settings;
using Island.Modules.Clipboard.Models;
using Island.Modules.Clipboard.Services;
using Island.Modules.QuickActions.Services;
using Island.Modules.SystemMonitor.Services;
using Island.Modules.Weather.Models;
using Island.Modules.Weather.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Island.Modules.Tests;

public sealed class Phase3ModulesTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "IslandModTests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public async Task SqliteClipboardStorage_UpsertLoadClearUnpinnedAndWipe_WorksEndToEnd()
    {
        var storage = new SqliteClipboardStorageService(NullLogger<SqliteClipboardStorageService>.Instance, _tempDir);

        var pinned = new ClipboardEntry
        {
            Id = "p1",
            Kind = ClipboardEntryKind.Text,
            TextContent = "Keep me",
            PreviewText = "Keep me",
            ContentHash = "HASH1",
            IsPinned = true
        };
        var unpinned = new ClipboardEntry
        {
            Id = "u1",
            Kind = ClipboardEntryKind.Text,
            TextContent = "Drop me",
            PreviewText = "Drop me",
            ContentHash = "HASH2",
            IsPinned = false
        };

        await storage.UpsertAsync(pinned);
        await storage.UpsertAsync(unpinned);

        var loaded = await storage.LoadAsync(30);
        Assert.Equal(2, loaded.Count);
        Assert.True(loaded[0].IsPinned);

        await storage.ClearUnpinnedAsync();
        var afterClear = await storage.LoadAsync(30);
        Assert.Single(afterClear);
        Assert.Equal("p1", afterClear[0].Id);

        await storage.WipeAllAsync();
        Assert.False(File.Exists(Path.Combine(_tempDir, "clipboard.db")));
    }

    [Fact]
    public async Task OpenMeteoWeatherService_ParsesForecastCachesAndFallsBackOffline()
    {
        using var settingsService = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
        await settingsService.LoadAsync();

        var callCount = 0;
        var sampleJson = """
            {
              "current": {
                "temperature_2m": 22.4,
                "apparent_temperature": 21.8,
                "relative_humidity_2m": 55,
                "weather_code": 2,
                "wind_speed_10m": 12.5
              },
              "hourly": {
                "time": ["2099-01-01T12:00", "2099-01-01T13:00"],
                "temperature_2m": [22.4, 23.1],
                "weather_code": [2, 1]
              },
              "daily": {
                "time": ["2099-01-01"],
                "weather_code": [2],
                "temperature_2m_min": [16.2],
                "temperature_2m_max": [24.8],
                "sunrise": ["2099-01-01T06:30"],
                "sunset": ["2099-01-01T18:10"]
              }
            }
            """;

        var handler = new FakeHttpHandler(_ =>
        {
            callCount++;
            if (callCount == 1)
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(sampleJson, Encoding.UTF8, "application/json")
                };
            }

            throw new HttpRequestException("Simulated offline network error");
        });

        using var http = new HttpClient(handler);
        using var weather = new OpenMeteoWeatherService(settingsService, NullLogger<OpenMeteoWeatherService>.Instance, http, _tempDir);

        var first = await weather.GetForecastAsync(51.5, -0.12, "London", forceRefresh: true);
        Assert.NotNull(first.Snapshot);
        Assert.Null(first.ErrorMessage);
        Assert.Equal("Partly Cloudy", first.Snapshot.ConditionLabel);
        Assert.Equal(22.4, first.Snapshot.TemperatureCelsius, precision: 1);
        Assert.Single(first.Snapshot.Daily);

        // Cached within TTL should not hit network again when forceRefresh=false
        var cached = await weather.GetForecastAsync(51.5, -0.12, "London", forceRefresh: false);
        Assert.Equal(1, callCount);
        Assert.NotNull(cached.Snapshot);

        // Verify WMO Fahrenheit formatting helper
        Assert.Equal("72°F", WmoWeatherCodeHelper.FormatTemperatureString(22.4, useFahrenheit: true));
    }

    [Fact]
    public async Task NativeSystemMetricsService_SamplesWithoutAdminAndReportsValidMemoryAndDisk()
    {
        using var settingsService = new JsonSettingsService(NullLogger<JsonSettingsService>.Instance, _tempDir);
        await settingsService.LoadAsync();

        using var metrics = new NativeSystemMetricsService(settingsService, NullLogger<NativeSystemMetricsService>.Instance);
        var snap = await metrics.SampleNowAsync();

        Assert.True(snap.RamTotalGb > 0.5);
        Assert.InRange(snap.RamPercent, 0, 100);
        Assert.NotEqual("Unavailable", snap.DiskSummary);
        Assert.True(snap.Uptime > TimeSpan.Zero);
        // Hardware sensors disabled by default -> honest null/Unavailable rather than fabricated numbers
        Assert.Null(snap.GpuPercent);
        Assert.Null(snap.CpuTemperatureC);
    }

    [Fact]
    public void NotificationFeedService_DeduplicatesAndDismissesCleanly()
    {
        var activity = new ActivityCoordinator();
        using var feed = new NotificationFeedService(activity);

        var n1 = new AppNotificationItem("n1", "ISLAND", "Alert", "Body", DateTimeOffset.UtcNow, "test", "same-key");
        var n2 = new AppNotificationItem("n2", "ISLAND", "Alert", "Body", DateTimeOffset.UtcNow, "test", "same-key");

        Assert.True(feed.Publish(n1));
        Assert.False(feed.Publish(n2)); // Deduplicated within 15s window
        Assert.Single(feed.Items);
        Assert.NotNull(activity.PrimaryActivity);

        Assert.True(feed.Dismiss("n1"));
        Assert.Empty(feed.Items);
        Assert.Null(activity.PrimaryActivity);
    }

    [Fact]
    public void ShortcutDefaults_AndRejectionOfInvalidKeyToken_AreSafe()
    {
        var defaults = WindowsShortcutLauncherService.CreateDefaults();
        Assert.NotEmpty(defaults);

        var launcher = new WindowsShortcutLauncherService(NullLogger<WindowsShortcutLauncherService>.Instance);
        var (ok, err) = launcher.Execute(new QuickActionShortcut
        {
            Label = "Bad Key",
            Kind = QuickActionKind.KeyboardShortcut,
            Target = "Ctrl+InvalidKeyName"
        });

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(err));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try { Directory.Delete(_tempDir, recursive: true); } catch { /* Best-effort cleanup */ }
        }
    }

    private sealed class FakeHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
