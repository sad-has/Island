using System.IO;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;
using Island.Core.Enums;
using Island.Themes;
using Xunit;

namespace Island.Modules.Tests;

public sealed class AestheticThemesIntegrationTests
{
    [Fact]
    public Task ThemeService_AppliesGlassmorphismNeumorphismClaymorphismAndRestoresDarkCleanly() =>
        RunOnStaDispatcherAsync(() =>
        {
            var themesDir = LocateThemesProjectDirectory();
            var targetResources = new ResourceDictionary();
            var service = new ThemeService();

            ResourceDictionary LoadFromPackUri(string packUri)
            {
                const string marker = ";component/";
                var idx = packUri.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                Assert.True(idx >= 0);
                var relative = packUri[(idx + marker.Length)..].Replace('/', Path.DirectorySeparatorChar);
                var fullPath = Path.Combine(themesDir, relative);
                using var stream = File.OpenRead(fullPath);
                return (ResourceDictionary)XamlReader.Load(stream);
            }

            service.ApplyThemeToResources(targetResources, LoadFromPackUri, IslandThemeMode.Glassmorphism, "#60A5FA", 0.88);
            Assert.Equal(IslandThemeMode.Glassmorphism, service.CurrentTheme);
            Assert.True(service.IsDarkSurface);
            Assert.Equal("Glass", targetResources["IslandThemeStyleKind"]);
            Assert.IsType<LinearGradientBrush>(targetResources["IslandSurfaceBrush"]);

            // Simulate community theme override then switch directly to Neumorphism/Claymorphism -> must NOT leak stale dark brushes!
            service.ApplyThemeToResources(
                targetResources,
                LoadFromPackUri,
                IslandThemeMode.Dark,
                "#7DD3FC",
                0.94,
                communityTheme: SeasonalClimateThemeFactory.Resolve(SeasonalClimateThemeFactory.BuildDefaultPack(), null));
            Assert.Equal("winter", service.ActiveSeasonKey);

            service.ApplyThemeToResources(targetResources, LoadFromPackUri, IslandThemeMode.Neumorphism, "#4B7BEC", 0.94);
            Assert.Equal(IslandThemeMode.Neumorphism, service.CurrentTheme);
            Assert.False(service.IsDarkSurface);
            Assert.Equal("Neumorphic", targetResources["IslandThemeStyleKind"]);
            Assert.IsType<LinearGradientBrush>(targetResources["IslandCardBrush"]);
            Assert.Equal(Color.FromRgb(0x1E, 0x29, 0x3B), ((SolidColorBrush)targetResources["IslandTextPrimaryBrush"]).Color);

            service.ApplyThemeToResources(targetResources, LoadFromPackUri, IslandThemeMode.Claymorphism, "#5282F2", 0.94);
            Assert.Equal(IslandThemeMode.Claymorphism, service.CurrentTheme);
            Assert.False(service.IsDarkSurface);
            Assert.Equal("Claymorphic", targetResources["IslandThemeStyleKind"]);
            Assert.Equal(new CornerRadius(22), targetResources["IslandCardRadius"]);
            Assert.Equal(new CornerRadius(14), targetResources["IslandChipRadius"]);
            Assert.Equal(Color.FromRgb(0x18, 0x20, 0x32), ((SolidColorBrush)targetResources["IslandTextPrimaryBrush"]).Color);

            service.ApplyThemeToResources(targetResources, LoadFromPackUri, IslandThemeMode.Dark, "#5B8DEF", 0.94);
            Assert.Equal(IslandThemeMode.Dark, service.CurrentTheme);
            Assert.True(service.IsDarkSurface);
            Assert.Equal("Flat", targetResources["IslandThemeStyleKind"]);
            Assert.Equal(new CornerRadius(14), targetResources["IslandCardRadius"]);
            Assert.IsType<SolidColorBrush>(targetResources["IslandSurfaceBrush"]);
        });

    [Fact]
    public Task ThemeService_AppliesMaterialJsonPacksAndCustomOverridesWithoutFlatteningDefaultGradients() =>
        RunOnStaDispatcherAsync(() =>
        {
            var themesDir = LocateThemesProjectDirectory();
            var tempPackDir = Path.Combine(Path.GetTempPath(), $"IslandMaterialPackTest_{Guid.NewGuid():N}");
            try
            {
                var communityService = new CommunityThemeService(tempPackDir);
                communityService.EnsureDefaultCommunityPacks();

                var targetResources = new ResourceDictionary();
                var service = new ThemeService();

                ResourceDictionary LoadFromPackUri(string packUri)
                {
                    const string marker = ";component/";
                    var idx = packUri.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                    Assert.True(idx >= 0);
                    var relative = packUri[(idx + marker.Length)..].Replace('/', Path.DirectorySeparatorChar);
                    var fullPath = Path.Combine(themesDir, relative);
                    using var stream = File.OpenRead(fullPath);
                    return (ResourceDictionary)XamlReader.Load(stream);
                }

                var clayPack = communityService.ResolveTheme("Claymorphism");
                Assert.NotNull(clayPack);
                service.ApplyThemeToResources(targetResources, LoadFromPackUri, IslandThemeMode.Dark, "#5B8DEF", 0.94, communityTheme: clayPack);
                Assert.Equal(IslandThemeMode.Claymorphism, service.CurrentTheme);
                Assert.False(service.IsDarkSurface);
                Assert.Equal("Claymorphic", targetResources["IslandThemeStyleKind"]);
                Assert.IsType<LinearGradientBrush>(targetResources["IslandCardBrush"]);

                var glassPack = communityService.ResolveTheme("Glassmorphism");
                Assert.NotNull(glassPack);
                service.ApplyThemeToResources(targetResources, LoadFromPackUri, IslandThemeMode.Dark, "#5B8DEF", 0.94, communityTheme: glassPack);
                Assert.Equal(IslandThemeMode.Glassmorphism, service.CurrentTheme);
                Assert.True(service.IsDarkSurface);
                Assert.Equal("Glass", targetResources["IslandThemeStyleKind"]);
                Assert.IsType<LinearGradientBrush>(targetResources["IslandCardBrush"]);

                // Custom JSON tweak atop Neumorphism preserves Neumorphic geometry & bevels while applying custom card color
                var customNeu = MaterialThemePackFactory.CreateNeumorphismPack();
                customNeu.CardColorHex = "#EDE9FE";
                service.ApplyThemeToResources(targetResources, LoadFromPackUri, IslandThemeMode.Dark, "#5B8DEF", 0.94, communityTheme: customNeu);
                Assert.Equal(IslandThemeMode.Neumorphism, service.CurrentTheme);
                Assert.Equal("Neumorphic", targetResources["IslandThemeStyleKind"]);
                Assert.Equal(Color.FromRgb(0xED, 0xE9, 0xFE), ((SolidColorBrush)targetResources["IslandCardBrush"]).Color);
            }
            finally
            {
                if (Directory.Exists(tempPackDir))
                {
                    try { Directory.Delete(tempPackDir, recursive: true); } catch { }
                }
            }
        });

    private static string LocateThemesProjectDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "src", "Island.Themes");
            if (Directory.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate src/Island.Themes directory.");
    }

    private static Task RunOnStaDispatcherAsync(Action action)
    {
        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(dispatcher));
            try
            {
                action();
                tcs.SetResult();
            }
            catch (Exception ex)
            {
                tcs.SetException(ex);
            }
            finally
            {
                dispatcher.BeginInvokeShutdown(DispatcherPriority.Background);
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return tcs.Task;
    }
}
