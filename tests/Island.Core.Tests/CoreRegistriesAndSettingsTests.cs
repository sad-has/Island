using Island.Core.Models;
using Island.Core.Modules;
using Island.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Island.Core.Tests;

public sealed class CoreRegistriesAndSettingsTests
{
    [Fact]
    public void ActivityCoordinator_OrdersByPriorityAndUpdatesInPlace()
    {
        var coordinator = new ActivityCoordinator();
        var low = new IslandActivityItem("a", "mod1", "Low", Priority: 1);
        var high = new IslandActivityItem("b", "mod2", "High", Priority: 10);

        coordinator.PublishOrUpdate(low);
        coordinator.PublishOrUpdate(high);

        Assert.Equal("b", coordinator.PrimaryActivity?.Id);

        coordinator.PublishOrUpdate(new IslandActivityItem("a", "mod1", "Low Updated", Priority: 20));
        Assert.Equal(2, coordinator.ActiveItems.Count);
        Assert.Equal("Low Updated", coordinator.PrimaryActivity?.Title);

        Assert.True(coordinator.Dismiss("a"));
        Assert.False(coordinator.Dismiss("missing"));
        Assert.Equal("b", coordinator.PrimaryActivity?.Id);
    }

    [Fact]
    public async Task ModuleRegistry_IsolatesFaultedModulesAndShutsDownActiveOnesInReverseOrder()
    {
        var shutdownOrder = new List<string>();
        var registry = new ModuleRegistry();

        registry.Register(new StubModule("good-1", 1, shouldFailInit: false, shutdownOrder));
        registry.Register(new StubModule("bad-2", 2, shouldFailInit: true, shutdownOrder));
        registry.Register(new StubModule("good-3", 3, shouldFailInit: false, shutdownOrder));

        var services = new ServiceCollection();
        registry.RegisterServices(services);
        await using var sp = services.BuildServiceProvider();

        await registry.InitializeEnabledModulesAsync(sp, null);

        Assert.Equal(ModuleLifecycleState.Active, registry.Entries[0].State);
        Assert.Equal(ModuleLifecycleState.Faulted, registry.Entries[1].State);
        Assert.NotNull(registry.Entries[1].LastError);
        Assert.Equal(ModuleLifecycleState.Active, registry.Entries[2].State);

        await registry.ShutdownAllAsync();

        Assert.Equal(["good-3", "good-1"], shutdownOrder);
        Assert.Equal(ModuleLifecycleState.Stopped, registry.Entries[0].State);
        Assert.Equal(ModuleLifecycleState.Stopped, registry.Entries[2].State);
    }

    [Fact]
    public void IslandSettings_Normalize_ClampsOutOfRangeValues()
    {
        var settings = new IslandSettings
        {
            BackgroundOpacity = 0.1,
            CollapsedWidth = 20,
            ExpandedWidth = 9999,
            AccentColorHex = "invalid",
            HoverExpandDelayMs = -50,
            AutoCollapseDelayMs = 10,
            FontScale = 3.5
        };

        settings.Normalize();

        Assert.Equal(IslandSettings.MinOpacity, settings.BackgroundOpacity);
        Assert.Equal(IslandSettings.MinCollapsedWidth, settings.CollapsedWidth);
        Assert.Equal(IslandSettings.MaxExpandedWidth, settings.ExpandedWidth);
        Assert.Equal("#5B8DEF", settings.AccentColorHex);
        Assert.Equal(0, settings.HoverExpandDelayMs);
        Assert.Equal(300, settings.AutoCollapseDelayMs);
        Assert.Equal(IslandSettings.MaxFontScale, settings.FontScale);
    }

    [Fact]
    public void ThemePresets_ProvideValidHexColors()
    {
        Assert.NotEmpty(ThemePresets.Accents);
        Assert.All(ThemePresets.Accents, preset =>
        {
            Assert.False(string.IsNullOrWhiteSpace(preset.Name));
            Assert.StartsWith("#", preset.Hex);
            Assert.Equal(7, preset.Hex.Length);
        });
    }

    private sealed class StubModule(
        string id,
        int order,
        bool shouldFailInit,
        List<string> shutdownOrder) : IIslandModule
    {
        public ModuleDescriptor Descriptor { get; } = new(id, id, "Test stub", "1.0.0", order, EnabledByDefault: true);

        public void RegisterServices(IServiceCollection services) { }

        public Task InitializeAsync(IServiceProvider serviceProvider, CancellationToken cancellationToken = default)
        {
            if (shouldFailInit)
            {
                throw new InvalidOperationException("Simulated module error");
            }

            return Task.CompletedTask;
        }

        public Task ShutdownAsync(CancellationToken cancellationToken = default)
        {
            shutdownOrder.Add(Descriptor.Id);
            return Task.CompletedTask;
        }
    }
}
