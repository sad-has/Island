using System.IO;
using System.Windows.Threading;
using Island.Core.Interfaces;
using Island.Core.Models;
using Island.Core.Modules;
using Island.Core.Services;
using Island.Infrastructure.Settings;
using Island.Modules.Clipboard;
using Island.Modules.Clipboard.Services;
using Island.Modules.Notifications;
using Island.Modules.QuickActions;
using Island.Modules.SystemMonitor;
using Island.Modules.SystemMonitor.Services;
using Island.Modules.Weather;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Island.Modules.Tests;

public sealed class Phase5IntegrationTests : IDisposable
{
    private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "IslandPhase5Tests_" + Guid.NewGuid().ToString("N"));

    [Fact]
    public Task AllFeatureModules_InitializeDisableReenableAndShutdownCleanly() =>
        RunOnStaDispatcherAsync(async () =>
        {
            if (!UriParser.IsKnownScheme("pack"))
            {
                _ = System.IO.Packaging.PackUriHelper.UriSchemePack;
            }

            var services = new ServiceCollection();
            services.AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance);
            services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));

            var registry = new ModuleRegistry();
            services.AddSingleton<IModuleRegistry>(registry);
            services.AddSingleton<IActivityCoordinator, ActivityCoordinator>();
            services.AddSingleton<IIslandStateCoordinator, IslandStateCoordinator>();
            services.AddSingleton<INotificationFeedService, NotificationFeedService>();
            services.AddSingleton<ISettingsService>(sp =>
                new JsonSettingsService(sp.GetRequiredService<ILogger<JsonSettingsService>>(), _tempDir));

            registry.Register(new ClipboardModule());
            registry.Register(new WeatherModule());
            registry.Register(new SystemMonitorModule());
            registry.Register(new QuickActionsModule());
            registry.Register(new NotificationsModule());
            registry.RegisterServices(services);

            await using var provider = services.BuildServiceProvider();
            var settingsService = provider.GetRequiredService<ISettingsService>();
            await settingsService.LoadAsync();

            // Resolve ClipboardHistoryService on the STA Dispatcher thread so HwndSource attaches natively.
            _ = provider.GetRequiredService<IClipboardHistoryService>();

            await registry.InitializeEnabledModulesAsync(provider, enabledModuleIds: null, disabledModuleIds: null);
            Assert.Equal(5, registry.Entries.Count);
            Assert.All(registry.Entries, e => Assert.Equal(ModuleLifecycleState.Active, e.State));

            // Disable every module at runtime (simulating Studio toggles) then re-enable them.
            foreach (var id in new[] { "system-monitor", "weather", "notifications", "clipboard", "quick-actions" })
            {
                await registry.SetModuleEnabledAsync(id, false, provider);
                Assert.Equal(ModuleLifecycleState.Stopped, registry.Entries.First(e => e.Descriptor.Id == id).State);

                await registry.SetModuleEnabledAsync(id, true, provider);
                Assert.Equal(ModuleLifecycleState.Active, registry.Entries.First(e => e.Descriptor.Id == id).State);
            }

            // Verify SystemMonitor continues sampling cleanly after stop/restart cycle.
            var metricsService = provider.GetRequiredService<ISystemMetricsService>();
            var sample = await metricsService.SampleNowAsync();
            Assert.True(sample.RamTotalGb > 0);

            // Verify Clipboard respects privacy-by-default after restart.
            var clipboardService = provider.GetRequiredService<IClipboardHistoryService>();
            Assert.False(clipboardService.IsPersistenceEnabled);

            await registry.ShutdownAllAsync();
            Assert.All(registry.Entries, e => Assert.Equal(ModuleLifecycleState.Stopped, e.State));
        });

    private static Task RunOnStaDispatcherAsync(Func<Task> action)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));

            async Task ExecuteAsync()
            {
                try
                {
                    await action();
                    tcs.TrySetResult();
                }
                catch (Exception ex)
                {
                    tcs.TrySetException(ex);
                }
                finally
                {
                    dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
                }
            }

            _ = ExecuteAsync();
            Dispatcher.Run();
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.IsBackground = true;
        thread.Start();
        return tcs.Task;
    }

    [Fact]
    public void NotificationFeedService_EnforcesMaxCapacityAndCleanDisposal()
    {
        var activity = new ActivityCoordinator();
        using var feed = new NotificationFeedService(activity);

        for (var i = 0; i < 75; i++)
        {
            var published = feed.Publish(
                new AppNotificationItem($"id-{i}", "TestApp", $"Title {i}", $"Body {i}", DateTimeOffset.UtcNow, "test", $"k-{i}"),
                autoExpire: TimeSpan.FromSeconds(10));
            Assert.True(published);
        }

        // Enforces MaxStoredNotifications (50) without unbounded memory growth.
        Assert.Equal(50, feed.Items.Count);
        Assert.Equal("id-74", feed.Items[0].Id);

        feed.Dispose();

        Assert.Throws<ObjectDisposedException>(() =>
            feed.Publish(new AppNotificationItem("after", "TestApp", "After", "Body", DateTimeOffset.UtcNow, "test", "after")));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch
            {
                // Best-effort temp cleanup
            }
        }
    }
}
