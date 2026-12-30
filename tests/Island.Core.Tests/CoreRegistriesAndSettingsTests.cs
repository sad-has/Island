using Island.Core.Enums;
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

    [Theory]
    [InlineData("Ctrl+Alt+Space", HotkeyChordParser.KeyModifiers.Control | HotkeyChordParser.KeyModifiers.Alt, 0x20u)]
    [InlineData("Ctrl+Shift+V", HotkeyChordParser.KeyModifiers.Control | HotkeyChordParser.KeyModifiers.Shift, (uint)'V')]
    [InlineData("Win+F9", HotkeyChordParser.KeyModifiers.Win, 0x78u)]
    public void HotkeyChordParser_AcceptsValidChords(string chord, HotkeyChordParser.KeyModifiers expectedMods, uint expectedVk)
    {
        var ok = HotkeyChordParser.TryParse(chord, out var mods, out var vk, out var error);
        Assert.True(ok, error);
        Assert.Null(error);
        Assert.Equal(expectedMods, mods);
        Assert.Equal(expectedVk, vk);
    }

    [Theory]
    [InlineData("")]
    [InlineData("Space")]
    [InlineData("Ctrl+Alt")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+NotAKey")]
    public void HotkeyChordParser_RejectsInvalidChords(string chord)
    {
        var ok = HotkeyChordParser.TryParse(chord, out _, out _, out var error);
        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public async Task ModuleRegistry_HonorsDisabledIdsAndSupportsRuntimeToggle()
    {
        var registry = new ModuleRegistry();
        var shutdowns = new List<string>();
        registry.Register(new StubModule("mod.a", 1, false, shutdowns));
        registry.Register(new StubModule("mod.b", 2, false, shutdowns));

        using var provider = new ServiceCollection().BuildServiceProvider();
        await registry.InitializeEnabledModulesAsync(provider, enabledModuleIds: null, disabledModuleIds: ["mod.b"]);

        Assert.Equal(ModuleLifecycleState.Active, registry.Entries[0].State);
        Assert.Equal(ModuleLifecycleState.Registered, registry.Entries[1].State);

        await registry.SetModuleEnabledAsync("mod.b", true, provider);
        Assert.Equal(ModuleLifecycleState.Active, registry.Entries[1].State);

        await registry.SetModuleEnabledAsync("mod.a", false, provider);
        Assert.Equal(ModuleLifecycleState.Stopped, registry.Entries[0].State);
        Assert.Contains("mod.a", shutdowns);
    }

    [Fact]
    public void IslandSettings_NormalizesPhase4PropertiesAndDeepClones()
    {
        var original = new IslandSettings
        {
            IconSize = 99,
            FontFamilyName = "   ",
            ExpandedLayout = ExpandedLayoutMode.CompactGrid,
            DisabledModuleIds = ["weather"],
            ModuleOrder = ["clipboard", "quick-actions"],
            ToggleIslandHotkey = "Ctrl+Alt+Space"
        };

        original.Normalize();
        Assert.Equal(IslandSettings.MaxIconSize, original.IconSize);
        Assert.Equal("Segoe UI Variable", original.FontFamilyName);

        var clone = original.Clone();
        clone.DisabledModuleIds.Add("notifications");
        clone.ModuleOrder.Add("system-monitor");

        Assert.Single(original.DisabledModuleIds);
        Assert.Equal(2, original.ModuleOrder.Count);
        Assert.Equal(ExpandedLayoutMode.CompactGrid, clone.ExpandedLayout);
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
